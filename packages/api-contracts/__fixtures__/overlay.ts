/**
 * A worked example of the overlay pattern, over the fixture generation.
 *
 * Not production code and not a stand-in for the real rules in `overlays/`. What
 * this file exists to prove is the mechanics: that an overlay lives
 * outside `generated/`, that a rule on a leaf does not reach a generated parent,
 * and that re-composing the parent fixes it.
 */
import { FixtureLeaf, FixtureParentOne, FixtureParentTwo } from './generated/contract-shapes.zod'

/** Stands in for `ENRICHMENT_DATA_MAX_JSON_LENGTH`, at a size a test can reach. */
export const FIXTURE_BLOB_MAX_JSON_LENGTH = 64

/** The leaf rule: a whole-object constraint JSON Schema cannot carry. */
export const fixtureLeafSchema = FixtureLeaf.refine(
  (value) => JSON.stringify(value.blob).length <= FIXTURE_BLOB_MAX_JSON_LENGTH,
  { message: `blob must serialize to at most ${FIXTURE_BLOB_MAX_JSON_LENGTH} characters` },
)

// Every generated parent that embeds the leaf has to be re-composed, or the
// rule does not apply where the payload actually crosses the wire.
export const fixtureParentOneSchema = FixtureParentOne.extend({ leaf: fixtureLeafSchema })
export const fixtureParentTwoSchema = FixtureParentTwo.extend({ leaf: fixtureLeafSchema })
