namespace AmazoniaSombria.Core.Definitions;

/// <summary>
/// Content row that breaks its schema (unknown or missing keys in embedded JSON, out-of-range values).
/// Raised at load so a broken seed fails fast instead of shipping a silent default (§8.5, §11.2).
/// </summary>
public sealed class ContentValidationException : Exception
{
    public ContentValidationException(string contentId, string message)
        : base($"Content '{contentId}': {message}")
    {
        ContentId = contentId;
    }

    public ContentValidationException(string contentId, string message, Exception inner)
        : base($"Content '{contentId}': {message}", inner)
    {
        ContentId = contentId;
    }

    /// <summary>Id of the offending row (skill, enemy, item...).</summary>
    public string ContentId { get; }
}

/// <summary>How a load-time content parser reacts to an invalid row.</summary>
public enum ContentValidationMode
{
    /// <summary>Throw <see cref="ContentValidationException"/> (DEBUG builds and content tests).</summary>
    Strict,

    /// <summary>Log the error and disable only the offending row (Release builds).</summary>
    Lenient,
}
