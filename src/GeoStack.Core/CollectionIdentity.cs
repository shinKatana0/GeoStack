// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;

namespace GeoStack.Core;

public abstract record MediaIdentity;
public sealed record LocalLibraryItemIdentity(string LocalPathKey) : MediaIdentity;
public sealed record ImportedItemIdentity(string CollectionId, string SnapshotId, string RecordId) : MediaIdentity;
public sealed record OriginalLocator(string Type, string Value);
public sealed record PackagePreviewLocator(string Path);

public sealed class MediaItemIdComparer : IEqualityComparer<string>
{
    public static readonly MediaItemIdComparer Instance = new();
    private static bool Imported(string value) => value.StartsWith("imported:", StringComparison.Ordinal);
    public bool Equals(string? a, string? b) => a == null || b == null ? a == b : (Imported(a) || Imported(b) ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase).Equals(a, b);
    public int GetHashCode(string value) => (Imported(value) ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase).GetHashCode(value);
}

public sealed record ImportedMediaBinding(string CollectionId, string SnapshotId, string RecordId, string DisplayName,
    OriginalLocator? Locator, string? Sha256, long? Bytes, string MetadataJson);

public enum OriginalStatus { Verified, Unavailable, Unverifiable, ContentMismatch }
public sealed class VerifiedOriginal : IDisposable
{
    public FileStream? Stream { get; }
    public OriginalStatus Status { get; }
    private VerifiedOriginal(OriginalStatus status, FileStream? stream = null) { Status = status; Stream = stream; }
    public void Dispose() => Stream?.Dispose();
    public static async Task<VerifiedOriginal> OpenAsync(MediaItem media, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var binding = media.Imported;
        if (binding?.Locator is { Type: not "windows_path" } || string.IsNullOrEmpty(media.Path)) return new(OriginalStatus.Unavailable);
        FileStream stream;
        try { stream = new(media.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return new(OriginalStatus.Unavailable); }
        if (binding == null) return new(OriginalStatus.Verified, stream);
        if (binding.Sha256 == null || binding.Bytes == null) { stream.Dispose(); return new(OriginalStatus.Unverifiable); }
        try
        {
            var digest = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream, cancellationToken)).ToLowerInvariant();
            if (stream.Length != binding.Bytes || digest != binding.Sha256) { stream.Dispose(); return new(OriginalStatus.ContentMismatch); }
            stream.Position = 0; return new(OriginalStatus.Verified, stream);
        }
        catch { stream.Dispose(); throw; }
    }
}
