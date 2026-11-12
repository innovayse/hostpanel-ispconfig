using System.Net;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

/// <summary>
/// Response content that does not announce its length, the way a chunked answer does, so a reader must count the bytes
/// itself.
/// </summary>
internal sealed class UnannouncedContent : HttpContent
{
    /// <summary>The bytes the content writes.</summary>
    private readonly byte[] _bytes;

    /// <summary>Initializes the content.</summary>
    /// <param name="bytes">The bytes the content writes.</param>
    public UnannouncedContent(byte[] bytes)
    {
        _bytes = bytes;
    }

    /// <summary>Writes the bytes.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="context">The transport context.</param>
    /// <returns>A task that completes when the bytes are written.</returns>
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        return stream.WriteAsync(_bytes, 0, _bytes.Length);
    }

    /// <summary>Reports that the length is not known.</summary>
    /// <param name="length">Always zero.</param>
    /// <returns>Always <see langword="false"/>.</returns>
    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }
}
