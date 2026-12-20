namespace SasCodeHub.Services;

/// <summary>Raised when a draft cannot be saved; <see cref="Errors"/> lists every problem that must be fixed.</summary>
public sealed class PostValidationException(IReadOnlyList<string> errors) : Exception(string.Join("；", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
