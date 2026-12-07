namespace QuickFind.Core.Models;

/// <summary>
/// Mode indeks aktif yang digunakan oleh mesin pencari.
/// </summary>
public enum IndexMode
{
    None,
    Cache,
    StandardParallel,
    NtfsMft,
    Hybrid
}

/// <summary>
/// Tingkat keparahan notifikasi toast in-app.
/// </summary>
public enum ToastSeverity
{
    Info,
    Success,
    Warning,
    Error
}

/// <summary>
/// Model data pesan toast non-blocking pengganti dialog bawaan OS.
/// </summary>
public sealed record ToastMessage(
    Guid Id,
    string Title,
    string Message,
    ToastSeverity Severity);
