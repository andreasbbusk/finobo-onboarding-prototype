
namespace FinoboPlatform.ContractTests.Support.Probes;

/// <summary>
/// The routes and operation ids the OpenAPI probe host publishes, one per emitter
/// behaviour the annotations and enum shapes on a real endpoint would not exercise.
/// </summary>
internal static class OpenApiProbes
{
    /// <summary>Publishes <see cref="AnnotationProbe"/>, annotations and all.</summary>
    internal const string AnnotationsPath = "/__probe/annotations";

    /// <summary>Publishes <see cref="EnumOrderProbe"/>.</summary>
    internal const string EnumOrderPath = "/__probe/enum-order";

    /// <summary>Answers a body its schema is satisfied by.</summary>
    internal const string MatchingResponsePath = "/__probe/matching-response";

    /// <summary>Answers a body of the wrong type for its schema.</summary>
    internal const string MismatchedResponsePath = "/__probe/mismatched-response";

    /// <summary>Answers a body breaking a hoisted <c>format</c>.</summary>
    internal const string BadFormatResponsePath = "/__probe/bad-format-response";

    /// <summary>Answers a body breaking an inline <c>format</c>.</summary>
    internal const string BadInlineFormatResponsePath = "/__probe/bad-inline-format-response";

    /// <summary>Answers a body carrying a property no schema publishes.</summary>
    internal const string GrownResponsePath = "/__probe/grown-response";

    /// <summary>Answers after its request was aborted, which leaves the body empty.</summary>
    internal const string AbortedResponsePath = "/__probe/aborted-response";

    /// <summary>Answers an empty JSON body to a request that was not aborted.</summary>
    internal const string EmptyResponsePath = "/__probe/empty-response";

    /// <summary>The operation id of <see cref="AnnotationsPath"/>.</summary>
    internal const string AnnotationsOperation = "probeAnnotations";

    /// <summary>The operation id of <see cref="EnumOrderPath"/>.</summary>
    internal const string EnumOrderOperation = "probeEnumOrder";

    /// <summary>The operation id of <see cref="MatchingResponsePath"/>.</summary>
    internal const string MatchingResponseOperation = "probeMatchingResponse";

    /// <summary>The operation id of <see cref="MismatchedResponsePath"/>.</summary>
    internal const string MismatchedResponseOperation = "probeMismatchedResponse";

    /// <summary>The operation id of <see cref="BadFormatResponsePath"/>.</summary>
    internal const string BadFormatResponseOperation = "probeBadFormatResponse";

    /// <summary>The operation id of <see cref="BadInlineFormatResponsePath"/>.</summary>
    internal const string BadInlineFormatResponseOperation = "probeBadInlineFormatResponse";

    /// <summary>The operation id of <see cref="GrownResponsePath"/>.</summary>
    internal const string GrownResponseOperation = "probeGrownResponse";

    /// <summary>The operation id of <see cref="AbortedResponsePath"/>.</summary>
    internal const string AbortedResponseOperation = "probeAbortedResponse";

    /// <summary>The operation id of <see cref="EmptyResponsePath"/>.</summary>
    internal const string EmptyResponseOperation = "probeEmptyResponse";

    /// <summary>The tag every probe operation carries.</summary>
    internal const string ProbeTag = "probe";
}
