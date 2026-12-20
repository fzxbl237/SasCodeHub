using TKCode.Arc;

namespace SasCodeHub.Services;

/// <summary>Lets view models send Arc toasts without holding a reference to a control.</summary>
public static class UiFeedback
{
    public static event Action<string, string?, ToastKind>? Requested;

    public static void Success(string title, string? description = null) =>
        Requested?.Invoke(title, description, ToastKind.Success);

    public static void Info(string title, string? description = null) =>
        Requested?.Invoke(title, description, ToastKind.Info);

    public static void Warning(string title, string? description = null) =>
        Requested?.Invoke(title, description, ToastKind.Warning);

    public static void Error(string title, string? description = null) =>
        Requested?.Invoke(title, description, ToastKind.Error);
}
