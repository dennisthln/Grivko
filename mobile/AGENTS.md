# AGENTS.md — Flutter Project Engineering Guidelines

## Purpose
This document defines mandatory engineering guidelines for AI coding agents contributing to this Flutter application. Build a maintainable, scalable, testable, accessible, and performant product. Prefer simple, idiomatic Flutter solutions over unnecessary abstractions.

## 1. Core Principles
- Follow the existing project's architecture, naming conventions, state management, routing, and dependency injection before introducing alternatives.
- Make the smallest coherent change that fully solves the task. Avoid unrelated refactors.
- Favor readability, explicit behavior, and predictable data flow.
- Use sound null safety and strong typing. Avoid `dynamic` unless justified by an external boundary.
- Do not introduce dependencies without a concrete benefit and checking existing solutions.
- Never silently change public APIs, persistence formats, or backend contracts.
- Keep business logic out of widget build methods.

## 2. Reusable Widgets — Highest Priority
**Whenever a UI element or interaction is used in multiple places, extract it into a reusable widget.** Also consider extraction for a complex, independently meaningful component even before its second use.

- Reuse existing shared widgets before creating new ones.
- Extract repeated UI patterns such as buttons, inputs, status badges, cards, list rows, empty states, loading states, dialogs, filters, search fields, section headers, and confirmation flows.
- Design reusable widgets with clear, small, typed constructors and sensible defaults.
- Pass data and callbacks through parameters; do not hardcode screen-specific data, labels, colors, or navigation into shared widgets.
- Prefer composition and small focused widgets over giant configurable widgets, inheritance, or boolean-flag-heavy APIs.
- Keep reusable widgets presentation-focused. State ownership belongs at the lowest appropriate level; shared business state should live in the established state-management layer.
- Support loading, empty, error, disabled, and selected states when relevant.
- Ensure responsive layouts, text scaling, keyboard navigation, and accessibility semantics.
- Avoid premature abstraction: do not extract every `Padding`, `Text`, or one-line widget solely for reuse.
- If two components are almost identical, evaluate whether a shared base component plus composition is clearer than duplication.

Example:
```dart
class AppStatusBadge extends StatelessWidget {
  const AppStatusBadge({
    required this.label,
    required this.color,
    super.key,
  });

  final String label;
  final Color color;

  @override
  Widget build(BuildContext context) {
    return Semantics(
      label: 'Status: $label',
      child: DecoratedBox(
        decoration: BoxDecoration(
          color: color.withValues(alpha: 0.12),
          borderRadius: BorderRadius.circular(8),
        ),
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
          child: Text(label, style: TextStyle(color: color)),
        ),
      ),
    );
  }
}
```

## 3. Suggested Project Structure
Adapt this structure to the existing codebase rather than reorganizing everything automatically.

```text
lib/
  app/
    app.dart
    router/
    theme/
  core/
    constants/
    errors/
    extensions/
    network/
    utils/
  shared/
    widgets/
      buttons/
      cards/
      dialogs/
      feedback/
      forms/
      layout/
      status/
    models/
  features/
    work_orders/
      data/
        datasources/
        models/
        repositories/
      domain/
        entities/
        repositories/
        use_cases/          # Only when useful
      presentation/
        screens/
        widgets/
        state/
    customers/
    vehicles/
    scheduling/
    time_tracking/
    invoices/
  main.dart
test/
integration_test/
```

- Put application-wide components in `shared/widgets/`.
- Put feature-specific reusable widgets in `features/<feature>/presentation/widgets/`.
- Move a feature widget to `shared/` only when multiple features genuinely need it.
- Separate API/DTO models from domain entities when their responsibilities differ.
- Avoid importing presentation code into domain or data layers.
- Prefer feature-oriented organization over one giant folder for all screens and widgets.

## 4. UI, Design System, and Theming
- Use `ThemeData`, `ColorScheme`, `TextTheme`, and theme extensions for design tokens.
- Centralize spacing, border radii, typography, elevations, and common component styling.
- Never scatter arbitrary hex colors, font sizes, or spacing values across screens.
- Prefer Material 3 conventions unless the established design system specifies otherwise.
- Use `const` constructors and widgets where appropriate.
- Build responsive layouts for supported phone, tablet, and desktop sizes; use constraints and `LayoutBuilder` rather than device-name checks.
- Respect safe areas, text scaling, light/dark themes where supported, and localization.
- Do not duplicate the same styling logic across screens.
- Use semantic labels, appropriate focus handling, and sufficiently large touch targets.
- Prefer clear information hierarchy, consistent spacing, and restrained visual decoration.

## 5. State Management and Data Flow
- Continue using the state-management solution already adopted by the project. Do not mix Provider, Riverpod, Bloc, or other patterns without a clear architectural reason.
- Keep ephemeral UI state local and shared/business state in the appropriate controller/notifier/bloc.
- Represent asynchronous loading, success, empty, and failure states explicitly.
- Keep widgets declarative; avoid network requests and database writes inside `build()`.
- Dispose controllers, subscriptions, focus nodes, and other resources appropriately.
- Avoid redundant state, excessive rebuilds, and side effects during rendering.
- Use immutable state and models where practical.

## 6. API, Persistence, and Offline Behavior
- Centralize HTTP client configuration, authentication, timeouts, and error translation.
- Use typed request/response models and validate external data at boundaries.
- Keep backend-specific DTOs out of reusable UI widgets.
- Never hardcode credentials, API secrets, tokens, or environment-specific URLs.
- Store sensitive tokens using suitable secure storage, not plain preferences.
- Handle connectivity failures, retries, duplicate submissions, and session expiration gracefully.
- For offline-capable features, define the source of truth, local persistence, synchronization, conflict behavior, and idempotency explicitly.
- Do not assume an operation succeeded until the backend or local persistence layer confirms it.

## 7. Navigation and Forms
- Use the project's existing router and typed route arguments where possible.
- Keep navigation decisions outside generic reusable widgets; expose callbacks instead.
- Centralize validation rules when shared between forms or features.
- Handle keyboard types, input formatting, focus traversal, submission, validation messages, and unsaved changes consistently.
- Prevent accidental duplicate submissions and provide clear progress/error feedback.

## 8. Performance
- Prefer lazy lists (`ListView.builder`, slivers) for long datasets.
- Avoid expensive computation, decoding, or I/O inside `build()`.
- Minimize rebuild scope and use selectors or equivalent mechanisms where supported.
- Use stable keys when item identity matters; do not add keys everywhere without reason.
- Optimize images and cache only where it offers a measurable benefit.
- Measure performance before adding complicated optimization layers.

## 9. Testing and Quality
- Add or update unit tests for business rules and state transitions.
- Add widget tests for shared components, including important visual and interaction states.
- Add integration tests for critical user journeys where practical.
- Cover error paths, empty states, validation, and asynchronous behavior.
- Keep tests deterministic; mock external services at boundaries.
- Run, when available:
  ```bash
  dart format .
  flutter analyze
  flutter test
  ```
- Never claim tests passed unless they were actually executed successfully.
- Preserve existing test coverage and fix regressions introduced by the change.

## 10. Naming and Code Style
- Follow official Dart/Flutter style and project lint rules.
- Use `UpperCamelCase` for types, `lowerCamelCase` for variables/functions, and `snake_case.dart` for filenames.
- Name widgets by their responsibility (`WorkOrderCard`, `CustomerSearchField`) rather than vague names (`CustomWidget`, `HelperBox`).
- Prefer descriptive names and small functions over excessive comments.
- Document non-obvious decisions and public APIs that need explanation.
- Avoid massive files, deeply nested build methods, and catch-all utility classes.
- Avoid suppressing lints unless the reason is documented.

## 11. Security and Privacy
- Treat customer, employee, vehicle, and financial data as sensitive.
- Validate authorization on the backend; UI visibility is not access control.
- Avoid logging access tokens, personal information, payment details, or full API payloads containing sensitive data.
- Sanitize or validate untrusted input at the appropriate boundaries.
- Handle permissions and platform-specific capabilities explicitly.

## 12. Agent Workflow — Required for Every Task
1. Inspect nearby files, existing shared widgets, theme tokens, and state-management patterns.
2. Identify whether the requested feature can reuse an existing component.
3. Plan the smallest coherent implementation and its appropriate feature/shared location.
4. Implement focused, composable, typed widgets with data/callback-driven APIs.
5. Update relevant tests and account for loading, empty, error, and accessibility states.
6. Format and run analysis/tests where possible.
7. Summarize changes, files affected, verification performed, and any remaining limitations.

### Before Creating a New Widget, Ask
- Does an equivalent shared or feature widget already exist?
- Is this pattern repeated, or independently complex enough to justify extraction?
- Can its API be expressed with a few clear parameters and callbacks?
- Is it free from feature-specific business logic and hidden navigation?
- Does it use the project's design tokens and work across supported screen sizes?

## 13. Project-Specific Domain Guidance — Motorcycle Workshop
- Model work orders, customers, motorcycles, appointments, technicians, labor entries, parts, and invoices as distinct concepts.
- Keep status presentation reusable, but define status meanings and transitions in the domain layer.
- Avoid hardcoding motorcycle brands, job types, tax rates, currency formatting, or workflow states into widgets.
- Ensure monetary calculations use appropriate precise representations rather than binary floating-point arithmetic.
- Keep work-order list, detail, scheduling, and editing screens consistent through shared components.
- Require explicit confirmation for destructive actions and preserve traceability for consequential status changes.

## 14. Do Not
- Do not copy-paste nearly identical widgets into multiple screens.
- Do not introduce a new design system, state-management library, or architecture without justification.
- Do not place API calls, persistence logic, or complex business rules directly in widgets.
- Do not create an oversized `common_widgets.dart` or generic `utils.dart` dumping ground.
- Do not add abstractions that have no clear responsibility or practical reuse.
- Do not modify unrelated files merely to enforce style preferences.
- Do not silently ignore failures or replace meaningful errors with generic success messages.

**Default decision rule:** Reuse first, compose second, extract when valuable, and keep the solution simple.
