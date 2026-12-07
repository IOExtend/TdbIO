using TdbIO.Internal;
using static TdbIO.Internal.TrimBimContainerReader;

namespace TdbIO;

/// <summary>An encoded image embedded in the TrimBIM cache.</summary>
/// <param name="TextureIndex">The index in the texture vector.</param>
/// <param name="ImageBytes">The encoded image bytes stored in the cache.</param>
public readonly record struct TrimBimTexture(int TextureIndex, ReadOnlyMemory<byte> ImageBytes);

public sealed partial class TrimBimDocument
{
    private const int TextureVectorIndex = 5;

    /// <summary>Enumerates the embedded texture images in their stored order.</summary>
    /// <exception cref="InvalidDataException">The image table or byte vector is invalid.</exception>
    public IEnumerable<TrimBimTexture> ReadTextures()
    {
        var (vectors, count) = ReadGeometryVectors();
        if (count <= TextureVectorIndex) yield break;
        var (textures, textureCount) = ReadOffsetVector(vectors, TextureVectorIndex, sizeof(uint));
        for (int i = 0; i < textureCount; i++)
        {
            long texture = FollowOffset(Payload.Span, textures + sizeof(uint) * (long)i);
            long field = ReadTableField(Payload.Span, texture, 1)
                ?? throw FormatError.At("Missing TrimBIM texture bytes", texture);
            long bytes = FollowOffset(Payload.Span, field);
            int length = (int)ReadVectorCount(Payload.Span, bytes, sizeof(byte));
            yield return new TrimBimTexture(i, Payload.Slice((int)(bytes + sizeof(uint)), length));
        }
    }
}
