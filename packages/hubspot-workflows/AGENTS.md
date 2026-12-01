# AGENTS.md — packages/hubspot-workflows

Custom code for HubSpot workflow actions. Nothing in the repo imports it: HubSpot runs each `.cjs` file
on its own Node.js 24 runtime, and the repo keeps the source, the tests and the setup in
[`README.md`](README.md). Moved from the v4 calculator repo (`hubspot-workflows/`) in PLAT-777.

- **The repo is not the deploy.** A change here goes live only when someone pastes the file into the
  workflow's custom code action. Say in the PR which workflows need the paste.
- **Keep each file pasteable.** Top-level `require()` only, no imports of other files or packages, and
  `axios` is the only dependency (HubSpot provides it). The `module.exports` block at the bottom exists
  for the tests and is not pasted.
- **Not the backend.** These run inside HubSpot after a contact property changes; the backend's HubSpot
  writes are in [`docs/api/shared/hubspot-upload.md`](../../docs/api/shared/hubspot-upload.md). A
  `konverteringspunkt__c` value the backend writes must match a workflow trigger in the README.
