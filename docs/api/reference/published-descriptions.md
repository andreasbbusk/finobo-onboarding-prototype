# Published descriptions: which doc comments reach the document

Read this before rewriting any DTO comment. A member's published `description` comes from
**exactly two** XML elements, and everything else on the same member is invisible to the
document and to the generated client.

What a C# declaration publishes as a *schema* is [schema emission](schema-emission.md);
producing and gating the document is [the contract pipeline](contract-pipeline.md). The
one-line-per-tag convention these rules serve is in
[`apps/api/src/AGENTS.md`](../../../apps/api/src/AGENTS.md).

| On a request or response DTO | Published as `description`? |
| ---------------------------- | --------------------------- |
| `<summary>` on the type or on a property | **yes** |
| `<param>` on a positional record's parameter | **yes**: `LoginResponse`'s `<param name="User">` is `properties.user.description` |
| `<remarks>`, on the type or on a member | **no** |
| `<inheritdoc cref="X" path="/param"/>` | **no**, silently dropped |

**A `<summary>` on a published DTO member is API-consumer copy**, not a note to the next
maintainer: it is what an integrator reads in the generated client, and no test asserts its
text. Anything about C#, the emitter or the Zod half belongs in a `//` comment or here, never
in a description a caller will read.

**`<inheritdoc … path="/param"/>` is a silent weakening.** It is not resolved and not leaked
as raw XML either, so the member has no description and nothing fails. Repeat the
text instead: a positional record's `<param>` is cheap, and an empty description is not
visible from the source.

**A partial `<param>` set is legal, by suppression.** `CS1573` fires when some parameters carry
a `<param>` and others do not, and `Directory.Build.props` adds it to `NoWarn`, so document the
parameter that carries information and leave the self-evident ones bare. Turn that suppression
off and warnings-as-errors forces the boilerplate back.
