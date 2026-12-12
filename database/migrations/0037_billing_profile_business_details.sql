ALTER TABLE billing_profiles
  ADD COLUMN IF NOT EXISTS "BankName" varchar(120),
  ADD COLUMN IF NOT EXISTS "Iban" varchar(34),
  ADD COLUMN IF NOT EXISTS "Bic" varchar(11),
  ADD COLUMN IF NOT EXISTS "Phone" varchar(100),
  ADD COLUMN IF NOT EXISTS "Email" varchar(320),
  ADD COLUMN IF NOT EXISTS "Website" varchar(320);
