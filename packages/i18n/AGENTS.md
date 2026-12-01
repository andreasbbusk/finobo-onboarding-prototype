# AGENTS.md — packages/i18n

Single source of truth for translations, shared across web, admin, and future
mobile. The catalog (`messages/{da,en}.json`, inlang message format) is plain
JSON; each app compiles its own Paraglide runtime from `project.inlang/` (the
runtime is framework-specific, so it is not shipped from here).

- Namespace keys by feature/domain; keep `common` small (not a junk drawer).
- Prefer stable, descriptive keys.
- da/en parity is not enforced while English is compiled but not served (PLAT-740).
- Note: Paraglide is framework-agnostic and works in Expo (via `expo-localization`),
  but it is not in the React Native Directory, so `expo-doctor` warns — functional,
  just non-canonical for RN.
