// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>Public key files of RFC 4716 section 3.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class Rfc4716Tests
{
	[Fact]
	[Trait("Case", "TC-KEYS-004")]
	public void WrittenFile_HasTheMarkersAndKeepsKeyAndComment()
	{
		SshPublicKey key = KeyFixtures.PublicKey();

		string text = new SshPublicKeyFile { Key = key, Comment = "ada@server.example" }.Write();

		string[] lines = text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
		Assert.Equal(KeyFixtures.BEGIN, lines[0]);
		Assert.Equal(KeyFixtures.END, lines[^1]);
		Assert.EndsWith(Convert.ToBase64String(key.Blob.Span), string.Concat(lines[1..^1]), StringComparison.Ordinal);
		SshPublicKeyFile read = Parse(text);
		Assert.Equal(key.Blob.ToArray(), read.Key.Blob.ToArray());
		Assert.Equal("ada@server.example", read.Comment);
	}

	[Theory]
	[InlineData("no end")]
	[InlineData("other end")]
	[InlineData("text before")]
	[Trait("Case", "TC-KEYS-005")]
	public void MissingOrAlteredMarker_IsRejected(string kind)
	{
		string valid = KeyFixtures.File(KeyFixtures.PublicKey().Blob.Span);
		string text = kind switch
		{
			"no end" => valid.Replace(KeyFixtures.END, string.Empty, StringComparison.Ordinal),
			"other end" => valid.Replace(KeyFixtures.END, "---- END SSH2 PRIVATE KEY ----", StringComparison.Ordinal),
			_ => "a line before\n" + valid,
		};

		AssertRejected(text);
	}

	[Fact]
	[Trait("Case", "TC-KEYS-006")]
	public void Lines_AreAtMost72Bytes()
	{
		byte[] blob = RsaHostKey.Encode(65537, (BigInteger.One << 4095) + 1);
		SshPublicKey key = new() { KeyType = "ssh-rsa", Blob = blob };

		string text = new SshPublicKeyFile { Key = key, Comment = new string('é', 200) }.Write();

		Assert.All(text.ReplaceLineEndings("\n").Split('\n'), static line => Assert.True(Encoding.UTF8.GetByteCount(line) <= 72, line));
		Assert.Equal(blob, Parse(KeyFixtures.File(blob, "x-a: " + new string('a', 67))).Key.Blob.ToArray());
		AssertRejected(KeyFixtures.File(blob, "x-a: " + new string('a', 68)));
	}

	[Theory]
	[InlineData("\r")]
	[InlineData("\n")]
	[InlineData("\r\n")]
	[Trait("Case", "TC-KEYS-007")]
	public void EveryLineEnding_IsRead_AndThePlatformsWritten(string newLine)
	{
		SshPublicKey key = KeyFixtures.PublicKey();
		string text = KeyFixtures.File(key.Blob.Span, "Comment: c").Replace("\n", newLine, StringComparison.Ordinal);

		SshPublicKeyFile read = Parse(text);
		string written = read.Write();

		Assert.Equal(key.Blob.ToArray(), read.Key.Blob.ToArray());
		Assert.Equal(written.ReplaceLineEndings(Environment.NewLine), written);
	}

	[Fact]
	[Trait("Case", "TC-KEYS-008")]
	public void HeaderTags_AreAsciiOfAtMost64Bytes_InAnyCase()
	{
		byte[] blob = KeyFixtures.PublicKey().Blob.ToArray();
		string longest = "x-" + new string('a', 62);

		Assert.Equal("c", Parse(KeyFixtures.File(blob, "comment: c")).Comment);
		Assert.Equal("c", Parse(KeyFixtures.File(blob, "COMMENT: c")).Comment);
		Assert.Contains(new KeyValuePair<string, string>(longest, "v"), Parse(KeyFixtures.File(blob, longest + ": v")).Headers);
		AssertRejected(KeyFixtures.File(blob, longest + "a: v"));
		AssertRejected(KeyFixtures.File(blob, "x-é: v"));
	}

	[Fact]
	[Trait("Case", "TC-KEYS-009")]
	public void HeaderValues_ContinueWithABackslash_UpTo1024Bytes()
	{
		byte[] blob = KeyFixtures.PublicKey().Blob.ToArray();

		Assert.Equal("héllo wörld", Parse(KeyFixtures.File(blob, "Comment: héllo \\", "wörld")).Comment);
		Assert.Equal(new string('a', 1024), Parse(KeyFixtures.File(blob, Continued(1024))).Comment);
		AssertRejected(KeyFixtures.File(blob, Continued(1025)));
		AssertRejected(KeyFixtures.File(blob, "x-a: v\\"));
		AssertRejected($"{KeyFixtures.BEGIN}\nx-a: v\\\n");
	}

	// Only the backslash at the end of a line in the file continues it, so a value can end in one; and a comment that
	// is itself in quotes comes back with them.
	[Theory]
	[InlineData("ends in \\")]
	[InlineData("\\")]
	[InlineData("\"quoted\"")]
	[InlineData(" leading space")]
	[Trait("Case", "TC-KEYS-009")]
	public void WrittenHeaderValue_ReadsBackUnchanged(string value)
	{
		SshPublicKeyFile file = new()
		{
			Key = KeyFixtures.PublicKey(),
			Comment = value,
			Headers = [new("x-a", value), new("x-b", new string('b', 100) + value)],
		};

		SshPublicKeyFile read = Parse(file.Write());

		Assert.Equal(value, read.Comment);
		Assert.Equal(file.Headers, read.Headers);
		Assert.Equal(file.Key.Blob.ToArray(), read.Key.Blob.ToArray());
	}

	// What the format cannot carry is refused when it is written, not when the file is read again.
	[Theory]
	[InlineData("x-a", "two\nlines")]
	[InlineData("x a", "v")]
	[InlineData("x:a", "v")]
	[InlineData("", "v")]
	[Trait("Case", "TC-KEYS-008")]
	public void HeaderThatCannotBeWritten_IsRefused(string tag, string value)
	{
		SshPublicKeyFile file = new() { Key = KeyFixtures.PublicKey(), Headers = [new(tag, value)] };

		Assert.Throws<InvalidOperationException>(file.Write);
	}

	[Fact]
	[Trait("Case", "TC-KEYS-010")]
	public void UnknownHeaders_SurviveRewriting()
	{
		KeyValuePair<string, string>[] expected = [new("x-private", "1"), new("Unknown", "2")];
		SshPublicKeyFile read = Parse(KeyFixtures.File(KeyFixtures.PublicKey().Blob.Span, "x-private: 1", "Unknown: 2"));

		SshPublicKeyFile again = Parse(read.Write());

		Assert.Equal(expected, read.Headers);
		Assert.Equal(expected, again.Headers);
	}

	[Theory]
	[InlineData("a b", "a b")]
	[InlineData("\"a b\"", "a b")]
	[InlineData("\"a b", "\"a b")]
	[Trait("Case", "TC-KEYS-011")]
	public void MatchingQuotes_AreRemovedFromTheComment(string written, string expected) =>
		Assert.Equal(expected, Parse(KeyFixtures.File(KeyFixtures.PublicKey().Blob.Span, "Comment: " + written)).Comment);

	[Theory]
	[InlineData("!!!!")]
	[InlineData("AAAAA")]
	[InlineData("")]
	[InlineData("dGhpcyBpcyBub3QgYSBibG9i")]
	[Trait("Case", "TC-KEYS-012")]
	public void BodyThatIsNotAKey_IsRejected(string body) => AssertRejected($"{KeyFixtures.BEGIN}\n{body}\n{KeyFixtures.END}\n");

	[Fact]
	[Trait("Case", "TC-KEYS-013")]
	public async Task FileOverTheLimit_IsRejectedWithoutReadingTheRest()
	{
		byte[] file = Encoding.UTF8.GetBytes(KeyFixtures.File(KeyFixtures.PublicKey().Blob.Span));
		TestRegistry registry = KeyFixtures.Registry();

		foreach (int limit in (int[])[file.Length + 1, file.Length])
		{
			using MemoryStream stream = new(file);
			await SshPublicKeyFile.ReadAsync(stream, registry, new SshKeyFileOptions { MaximumFileSize = limit }, TestContext.Current.CancellationToken);
		}

		using MemoryStream over = new(file);
		SshKeyException exception = await Assert.ThrowsAsync<SshKeyException>(async () => await SshPublicKeyFile.ReadAsync(
			over,
			registry,
			new SshKeyFileOptions { MaximumFileSize = file.Length - 1 },
			TestContext.Current.CancellationToken));
		Assert.Equal(SshKeyFailure.LimitExceeded, exception.Failure);

		using EndlessStream endless = new();
		await Assert.ThrowsAsync<SshKeyException>(async () => await SshPublicKeyFile.ReadAsync(
			endless,
			registry,
			new SshKeyFileOptions { MaximumFileSize = 65536 },
			TestContext.Current.CancellationToken));
		Assert.InRange(endless.Delivered, 65536, 2 * 65536);
	}

	// A comment of the given number of bytes, in lines of at most 72.
	private static string[] Continued(int length)
	{
		string[] pieces = [.. new string('a', length).Chunk(60).Select(static piece => new string(piece))];

		return [.. pieces.Select((piece, index) => (index == 0 ? "Comment: " : string.Empty) + piece + (index < pieces.Length - 1 ? "\\" : string.Empty))];
	}

	// The text comes from outside, so it is bounded before it is split and decoded.
	[Fact]
	[Trait("Case", "TC-KEYS-023")]
	public void TextOverTheLimit_IsRefused()
	{
		string text = KeyFixtures.File(KeyFixtures.PublicKey().Blob.Span);

		SshKeyException configured = Assert.Throws<SshKeyException>(
			() => SshPublicKeyFile.Parse(text, KeyFixtures.Registry(), new SshKeyFileOptions { MaximumFileSize = text.Length - 1 }));
		SshKeyException byDefault = Assert.Throws<SshKeyException>(
			() => SshPublicKeyFile.Parse(new string('A', (1024 * 1024) + 1), KeyFixtures.Registry()));

		Assert.Equal((SshKeyFailure.LimitExceeded, SshKeyFailure.LimitExceeded), (configured.Failure, byDefault.Failure));
		Assert.NotNull(SshPublicKeyFile.Parse(text, KeyFixtures.Registry(), new SshKeyFileOptions { MaximumFileSize = text.Length }));
	}

	private static SshPublicKeyFile Parse(string text) => SshPublicKeyFile.Parse(text, KeyFixtures.Registry());

	private static void AssertRejected(string text) => Assert.ThrowsAny<SshKeyException>(() => Parse(text));

	/// <summary>A stream that never ends and counts what it has given.</summary>
	private sealed class EndlessStream : Stream
	{
		public long Delivered { get; private set; }

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			Array.Fill(buffer, (byte)'a', offset, count);
			Delivered += count;

			return count;
		}

		public override void Flush()
		{
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}
}
