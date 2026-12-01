# AGENTS.md — apps/api/src/FinoboPlatform.Infrastructure/Persistence

The data layer: the carve-outs that pin its folders and files, the data-layer, RLS-scope and Postgres-function reference pages, and binding rules 4 and 5.

## The carve-outs

These placements are not free choices. Each is the kind of thing a later reader "tidies up".


- **`Persistence/People/`, not `Persistence/Person/`.** A sub-namespace shadows a same-named type
  for every file in its parent, and `Persistence/Entities/Person.cs` is such a type. A
  `Persistence.Person` namespace makes the generated `PlatformDbContext.cs` fail on
  `DbSet<Person> People` with `CS0118: 'Person' is a namespace but is used like a type`. The
  plural is the name the context already publishes for that set.
- **`PlatformDbContext.cs` and `Persistence/Entities/` never move, and `Entities/` stays flat.**
  Three things pin them. `ScaffoldDriftTests` re-scaffolds and compares byte for byte. The
  `.editorconfig` suppression glob names both paths literally, so a moved file loses its four
  exemptions and fails the build. The drift gate enumerates `Entities/` with
  `EnumerateFiles("*.cs")` and no `SearchOption.AllDirectories`, so entities moved into
  subfolders would not error. The gate would stop seeing them, and drift would go unreported.

## Deep reference

Read the relevant page before you touch that area.

| Area | Read it before | What it covers |
| ---- | -------------- | -------------- |
| [The data layer](../../../../../docs/api/reference/data-layer.md) | writing a query, a repository or a migration | the connection and its pool ceiling, password versus access token, the startup assertions, what a repository may log about a failure, and re-scaffolding the `DbContext` |
| [The RLS scope](../../../../../docs/api/reference/rls-scope.md) | opening a scope, or choosing caller versus backend | `PlatformScope`, the two factories, the tripwire and its blind spots |
| [The Postgres functions](../../../../../docs/api/reference/postgres-functions.md) | calling or changing an RPC | the `SECURITY DEFINER` set, the role each runs as, and the grant matrix |

Rules 4 and 5 of the six binding rules (see [the deep reference](../../../AGENTS.md#deep-reference) in `apps/api/AGENTS.md`) come from the reference pages above:

4. **Every query runs inside a `PlatformScope`.** Outside one, `finobo_app` owns nothing and
   Postgres answers `42501`.
5. **`PlatformDbContext.cs` and `Persistence/Entities/` are generated and never hand-edited.**
   Everything else goes in `PlatformDbContext.Customizations.cs`.
