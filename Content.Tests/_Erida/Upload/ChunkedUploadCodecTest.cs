// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.IO;
using System.Text;
using Content.Shared._Erida.Upload;
using NUnit.Framework;
using Robust.Shared.Utility;

namespace Content.Tests._Erida.Upload;

[TestFixture]
[TestOf(typeof(ChunkedUploadCodec))]
public sealed class ChunkedUploadCodecTest
{
    [Test]
    public void RoundTripCompressedPrototypes()
    {
        var yaml1 = Encoding.UTF8.GetBytes(string.Join("\n",
            "- type: entity",
            "  id: TestChunkedProtoA",
            "  name: Test Chunked Prototype A",
            "  description: Repeated text repeated text repeated text repeated text repeated text"));
        var yaml2 = Encoding.UTF8.GetBytes(string.Join("\n",
            "- type: entity",
            "  id: TestChunkedProtoB",
            "  parent: TestChunkedProtoA",
            "  name: Test Chunked Prototype B",
            "  description: Repeated text repeated text repeated text repeated text repeated text"));

        var input = new List<ChunkedUploadFile>
        {
            new(new ResPath("pack/a.yml"), yaml1),
            new(new ResPath("pack/sub/b.yml"), yaml2),
        };

        var encoded = ChunkedUploadCodec.Encode(ChunkedUploadKind.Prototype, input, allowCompression: true);
        Assert.Multiple(() =>
        {
            Assert.That(encoded.Compressed, Is.True);
            Assert.That(encoded.WirePayload.Length, Is.LessThan(encoded.UncompressedBytes));
            Assert.That(encoded.FileCount, Is.EqualTo(2));
        });

        var decoded = ChunkedUploadCodec.Decode(
            encoded.WirePayload,
            encoded.Compressed,
            ChunkedUploadKind.Prototype,
            ChunkedUploadConstants.HardMaxUncompressedBatchBytes);

        Assert.That(decoded, Has.Count.EqualTo(2));
        Assert.That(decoded[0].RelativePath.CanonPath, Is.EqualTo("pack/a.yml"));
        Assert.That(decoded[0].Data, Is.EqualTo(yaml1));
        Assert.That(decoded[1].RelativePath.CanonPath, Is.EqualTo("pack/sub/b.yml"));
        Assert.That(decoded[1].Data, Is.EqualTo(yaml2));
    }

    [Test]
    public void SkipsCompressionForPreCompressedBinaries()
    {
        var fakePng = new byte[4096];
        for (var i = 0; i < fakePng.Length; i++)
        {
            fakePng[i] = (byte)(i % 251);
        }

        var input = new List<ChunkedUploadFile>
        {
            new(new ResPath("sprites/icon.png"), fakePng),
        };

        var encoded = ChunkedUploadCodec.Encode(ChunkedUploadKind.Resource, input, allowCompression: true);
        Assert.That(encoded.Compressed, Is.False);

        var decoded = ChunkedUploadCodec.Decode(
            encoded.WirePayload,
            encoded.Compressed,
            ChunkedUploadKind.Resource,
            ChunkedUploadConstants.HardMaxUncompressedBatchBytes);

        Assert.That(decoded, Has.Count.EqualTo(1));
        Assert.That(decoded[0].Data, Is.EqualTo(fakePng));
    }

    [Test]
    public void RejectsZipBombExceedingLimit()
    {
        var bigYaml = Encoding.UTF8.GetBytes(new string('A', 64 * 1024));
        var input = new List<ChunkedUploadFile>
        {
            new(new ResPath("bomb.yml"), bigYaml),
        };

        var encoded = ChunkedUploadCodec.Encode(ChunkedUploadKind.Prototype, input, allowCompression: true);
        Assert.That(encoded.Compressed, Is.True);
        Assert.That(encoded.WirePayload.Length, Is.LessThan(4096));

        Assert.Throws<InvalidDataException>(() =>
            ChunkedUploadCodec.Decode(encoded.WirePayload, encoded.Compressed, ChunkedUploadKind.Prototype, maxUncompressedBytes: 4096));
    }

    [TestCase("sprites/test.png", true)]
    [TestCase("pack/sub/proto.yml", true)]
    [TestCase("../escape.yml", false)]
    [TestCase("pack/../escape.yml", false)]
    [TestCase("/rooted/file.yml", false)]
    [TestCase("", false)]
    [TestCase(".", false)]
    public void ValidatesRelativeUploadPaths(string rawPath, bool expected)
    {
        var path = new ResPath(rawPath);
        Assert.That(ChunkedUploadConstants.IsValidRelativeUploadPath(path), Is.EqualTo(expected));
    }
}
