package workshop.invoice;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.mustangproject.Allowance;
import org.mustangproject.BankDetails;
import org.mustangproject.Contact;
import org.mustangproject.Invoice;
import org.mustangproject.Item;
import org.mustangproject.Product;
import org.mustangproject.ReferencedDocument;
import org.mustangproject.TradeParty;
import org.mustangproject.ZUGFeRD.Profiles;
import org.mustangproject.ZUGFeRD.ZUGFeRD2PullProvider;
import org.mustangproject.validator.ZUGFeRDValidator;

import java.io.OutputStream;
import java.io.PrintStream;
import java.math.BigDecimal;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardOpenOption;
import java.time.Instant;
import java.time.LocalDate;
import java.time.ZoneOffset;
import java.util.ArrayList;
import java.util.Date;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.TreeSet;

/**
 * Isolated Mustang adapter. Arguments contain only random private temp paths.
 * Stdout is a small result envelope; vendor diagnostics and invoice content are suppressed.
 */
public final class InvoiceTool {
    private static final String TOOL_VERSION = "Mustangproject 2.26.0";
    private static final String RULESET_VERSION = "EN16931 CII 1.3.16";
    private static final ObjectMapper JSON = new ObjectMapper();

    private InvoiceTool() { }

    public static void main(String[] args) {
        PrintStream resultOut = System.out;
        System.setOut(new PrintStream(OutputStream.nullOutputStream()));
        System.setErr(new PrintStream(OutputStream.nullOutputStream()));

        int exitCode = 0;
        ToolResult result;
        try {
            if (args.length != 2) throw new IllegalArgumentException();
            Path inputPath = Path.of(args[0]);
            Path xmlPath = Path.of(args[1]);
            if (Files.size(inputPath) > 1024 * 1024 || Files.exists(xmlPath)) throw new IllegalArgumentException();
            JsonNode source = JSON.readTree(inputPath.toFile());
            Invoice invoice = toInvoice(source);

            ZUGFeRD2PullProvider provider = new ZUGFeRD2PullProvider();
            provider.setProfile(Profiles.getByName("EN16931"));
            provider.generateXML(invoice);
            byte[] xml = provider.getXML();
            if (xml == null || xml.length == 0 || xml.length > 10 * 1024 * 1024) throw new IllegalStateException();
            Files.write(xmlPath, xml, StandardOpenOption.CREATE_NEW, StandardOpenOption.WRITE);

            ZUGFeRDValidator validator = new ZUGFeRDValidator();
            validator.disableNotices();
            String validationReport = validator.validate(xml, "invoice.xml");
            boolean valid = validator.wasCompletelyValid();
            TreeSet<String> ruleIds = new TreeSet<>();
            String ids = validator.getContext().getCSVIDResult();
            if (ids != null && !ids.isBlank()) {
                for (String id : ids.split(",")) {
                    String safe = id.trim();
                    if (safe.matches("[A-Z0-9][A-Z0-9._-]{0,79}")) ruleIds.add(safe);
                }
            }
            // Do not retain or emit the detailed report; it may include invoice values.
            if (validationReport == null || validationReport.isBlank()) throw new IllegalStateException();
            result = new ToolResult(valid, TOOL_VERSION, RULESET_VERSION, List.copyOf(ruleIds), valid ? null : "einvoice_validation_failed");
            if (!valid) exitCode = 2;
        } catch (Throwable ignored) {
            result = new ToolResult(false, TOOL_VERSION, RULESET_VERSION, List.of(), "einvoice_tool_failure");
            exitCode = 1;
        }

        System.setOut(resultOut);
        try {
            resultOut.println(JSON.writeValueAsString(result));
        } catch (Exception ignored) {
            resultOut.println("{\"valid\":false,\"toolVersion\":\"Mustangproject 2.26.0\",\"rulesetVersion\":\"EN16931 CII 1.3.16\",\"ruleIds\":[],\"errorCode\":\"einvoice_tool_failure\"}");
            exitCode = 1;
        }
        System.exit(exitCode);
    }

    private static Invoice toInvoice(JsonNode root) {
        JsonNode seller = required(root, "seller");
        JsonNode recipient = required(root, "recipient");
        JsonNode lines = required(root, "items");
        if (!lines.isArray() || lines.isEmpty() || lines.size() > 200) throw new IllegalArgumentException();

        String issueDate = requiredText(root, "issueDate");
        String dueDate = requiredText(root, "dueDate");
        Invoice invoice = new Invoice()
                .setNumber(requiredText(root, "invoiceNumber"))
                .setCurrency("EUR")
                .setIssueDate(date(issueDate))
                .setDueDate(date(dueDate))
                .setSender(toParty(seller, true))
                .setRecipient(toParty(recipient, false));

        String serviceDate = optionalText(root, "serviceDate");
        String periodStart = optionalText(root, "servicePeriodStart");
        String periodEnd = optionalText(root, "servicePeriodEnd");
        if (serviceDate != null && (periodStart != null || periodEnd != null)) throw new IllegalArgumentException();
        if (serviceDate != null) invoice.setDeliveryDate(date(serviceDate));
        else if (periodStart != null && periodEnd != null && !LocalDate.parse(periodStart).isAfter(LocalDate.parse(periodEnd)))
            invoice.setDetailedDeliveryPeriod(date(periodStart), date(periodEnd));
        else throw new IllegalArgumentException();

        String kind = requiredText(root, "kind");
        String originalNumber = optionalText(root, "originalInvoiceNumber");
        switch (kind) {
            case "Standard", "Advance", "Final" -> { }
            case "Correction" -> invoice.setCorrection(requiredValue(originalNumber));
            case "CreditNote" -> invoice.setCreditNote(requiredValue(originalNumber));
            case "DebitNote" -> {
                invoice.setInvoiceReferencedDocumentID(requiredValue(originalNumber));
                invoice.setDocumentCode("84");
            }
            default -> throw new IllegalArgumentException();
        }
        String note = optionalText(root, "notes");
        if (note != null) invoice.addNote(note);

        JsonNode settlements = root.path("settlements");
        BigDecimal prepaid = BigDecimal.ZERO;
        HashSet<String> referencedAdvances = new HashSet<>();
        if (!settlements.isMissingNode()) {
            if (!settlements.isArray() || settlements.size() > 50) throw new IllegalArgumentException();
            for (JsonNode settlement : settlements) {
                String advanceNumber = requiredText(settlement, "advanceInvoiceNumber");
                BigDecimal allocated = requiredDecimal(settlement, "allocatedAmount");
                BigDecimal net = requiredDecimal(settlement, "allocatedNet");
                BigDecimal tax = requiredDecimal(settlement, "allocatedTaxAmount");
                BigDecimal rate = requiredDecimal(settlement, "taxRate");
                String category = requiredText(settlement, "taxCategory");
                String reason = optionalText(settlement, "taxReason");
                if (allocated.signum() <= 0 || net.signum() < 0 || tax.signum() < 0 || net.add(tax).compareTo(allocated) != 0) throw new IllegalArgumentException();
                if (referencedAdvances.add(advanceNumber)) {
                    ReferencedDocument ref = new ReferencedDocument();
                    ref.setIssuerAssignedID(advanceNumber);
                    invoice.addInvoiceReferencedDocument(ref);
                }
                invoice.addNote("Vorausrechnung " + advanceNumber + "; Steuergruppe " + category + " " + rate.toPlainString() + "%" + (reason == null ? "" : " (" + reason + ")") + "; verrechnet netto " + net.toPlainString() + " EUR, Steuer " + tax.toPlainString() + " EUR, brutto " + allocated.toPlainString() + " EUR");
                prepaid = prepaid.add(allocated);
            }
        }
        if (prepaid.signum() > 0) {
            invoice.setTotalPrepaidAmount(prepaid);
            BigDecimal remaining = root.path("remainingDue").decimalValue();
            if (remaining.signum() < 0) throw new IllegalArgumentException();
            invoice.addNote("Restforderung nach Verrechnung der Vorauszahlungen: " + remaining.toPlainString() + " EUR");
        }

        for (JsonNode line : lines) invoice.addItem(toItem(line, kind));
        return invoice;
    }

    private static TradeParty toParty(JsonNode node, boolean isSeller) {
        TradeParty party = new TradeParty(
                requiredText(node, "legalName"),
                requiredText(node, "street"),
                requiredText(node, "postalCode"),
                requiredText(node, "city"),
                "DE");
        String vatId = optionalText(node, "vatId");
        String taxNumber = optionalText(node, "taxNumber");
        if (vatId != null) party.setVATID(vatId);
        if (taxNumber != null) party.setTaxID(taxNumber);
        if (isSeller) {
            String email = optionalText(node, "email");
            String phone = optionalText(node, "phone");
            if (email != null) party.setEmail(email);
            if (phone != null || email != null) party.setContact(new Contact(requiredText(node, "legalName"), phone, email));
            String iban = optionalText(node, "iban");
            String bic = optionalText(node, "bic");
            if (iban != null) {
                BankDetails bankDetails = new BankDetails(iban, bic);
                String bankName = optionalText(node, "bankName");
                if (bankName != null) bankDetails.setAccountName(bankName);
                party.addBankDetails(bankDetails);
            }
        }
        if (isSeller && vatId == null && taxNumber == null) throw new IllegalArgumentException();
        return party;
    }

    private static Item toItem(JsonNode node, String kind) {
        String category = requiredText(node, "taxCategory");
        BigDecimal rate = node.path("taxRate").isNumber() ? node.path("taxRate").decimalValue() : BigDecimal.ZERO;
        String reason = optionalText(node, "taxReason");
        String code;
        if ((category.equals("StandardRate") && rate.compareTo(new BigDecimal("19")) == 0) || (category.equals("ReducedRate") && rate.compareTo(new BigDecimal("7")) == 0 && reason != null)) code = "S";
        else if (category.equals("SmallBusiness19") && rate.signum() == 0 && reason != null) code = "E";
        else throw new IllegalArgumentException();

        String description = requiredText(node, "description");
        String unitCode = unitCode(requiredText(node, "unit"));
        BigDecimal quantity = requiredDecimal(node, "quantity");
        BigDecimal unitPrice = requiredDecimal(node, "unitPriceNet");
        if (quantity.signum() == 0 || unitPrice.signum() < 0 || (quantity.signum() < 0 && !List.of("Correction", "CreditNote").contains(kind))) throw new IllegalArgumentException();

        Product product = new Product(description, description, unitCode, rate).setTaxCategoryCode(code);
        if (code.equals("E")) product.setTaxExemptionReason(reason);
        Item item = new Item(product, unitPrice, quantity);
        BigDecimal discount = node.path("discountAmount").isNumber() ? node.path("discountAmount").decimalValue() : BigDecimal.ZERO;
        if (discount.signum() < 0 || (quantity.signum() > 0 && discount.compareTo(unitPrice.multiply(quantity)) > 0)) throw new IllegalArgumentException();
        if (discount.signum() > 0) item.addAllowance(new Allowance(discount).setReason("Vereinbarter Zeilenrabatt"));
        return item;
    }

    private static String unitCode(String unit) {
        return switch (unit.trim().toLowerCase(Locale.ROOT)) {
            case "std.", "stunde", "stunden", "h", "hour", "hours" -> "HUR";
            case "stk.", "stück", "stueck", "pcs", "piece", "pieces", "pauschale" -> "C62";
            case "min", "minute", "minuten" -> "MIN";
            case "km", "kilometer" -> "KMT";
            case "kg", "kilogramm" -> "KGM";
            case "l", "liter" -> "LTR";
            case "m", "meter" -> "MTR";
            default -> throw new IllegalArgumentException();
        };
    }

    private static Date date(String iso) {
        return Date.from(LocalDate.parse(iso).atStartOfDay().toInstant(ZoneOffset.UTC));
    }

    private static JsonNode required(JsonNode node, String field) {
        JsonNode value = node.get(field);
        if (value == null || value.isNull()) throw new IllegalArgumentException();
        return value;
    }

    private static String requiredText(JsonNode node, String field) {
        String value = optionalText(node, field);
        if (value == null || value.isBlank()) throw new IllegalArgumentException();
        return value;
    }

    private static String requiredValue(String value) {
        if (value == null || value.isBlank()) throw new IllegalArgumentException();
        return value;
    }

    private static String optionalText(JsonNode node, String field) {
        JsonNode value = node.get(field);
        if (value == null || value.isNull()) return null;
        if (!value.isTextual()) throw new IllegalArgumentException();
        String text = value.asText().trim();
        return text.isEmpty() ? null : text;
    }

    private static BigDecimal requiredDecimal(JsonNode node, String field) {
        JsonNode value = required(node, field);
        if (!value.isNumber()) throw new IllegalArgumentException();
        return value.decimalValue();
    }

    private record ToolResult(boolean valid, String toolVersion, String rulesetVersion, List<String> ruleIds, String errorCode) { }
}
