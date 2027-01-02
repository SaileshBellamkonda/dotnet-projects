// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GoldBull.LogMgmt.Evidence;

/// <summary>
/// The canonical form of rows and checkpoints, and the signer and file publisher. The expected bytes are laid out here by
/// hand from the format: a length of 4 bytes, big endian, before each text, -1 for none, and numbers big endian.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogCheckpointCanonicalTests
{
	private static readonly Guid _id = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");

	private static readonly DateTimeOffset _time = DateTimeOffset.UnixEpoch.AddTicks(12345670);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public void Row_Bytes_AreThoseOfTheFormat()
	{
		LogRowImage row = Row() with { Properties = new Dictionary<string, string?> { ["b"] = null, ["B"] = "", ["a"] = "1" } };

		List<byte> expected = [];
		expected.AddRange(Convert.FromHexString("00112233445566778899AABBCCDDEEFF"));
		expected.AddRange(Convert.FromHexString("00112233445566778899AABBCCDDEEFF"));
		Number(expected, 1234567);
		Text(expected, "Error");
		Text(expected, null);
		Text(expected, "");
		Text(expected, null);
		Text(expected, "déjà");
		Count(expected, 3);
		// Ordinal order: upper case first.
		Text(expected, "B");
		Text(expected, "");
		Text(expected, "a");
		Text(expected, "1");
		Text(expected, "b");
		Text(expected, null);
		Number(expected, 1234567);
		Text(expected, "writer");

		Assert.Equal(Convert.ToHexString([.. expected]), Convert.ToHexString(LogCheckpointCanonical.Row(row)));
	}

	[Fact]
	public void Row_TimesBelowAMicrosecond_DoNotChangeTheBytes()
		=> Assert.Equal(LogCheckpointCanonical.Row(Row()), LogCheckpointCanonical.Row(Row() with { Timestamp = _time.AddTicks(3) }));

	[Fact]
	public void Row_NoTextAndAnEmptyText_Differ()
		=> Assert.NotEqual(LogCheckpointCanonical.Row(Row()), LogCheckpointCanonical.Row(Row() with { TraceId = "" }));

	[Fact]
	public void Checkpoint_SignedForm_CoversEveryMemberButTheSignature()
	{
		LogCheckpoint checkpoint = Checkpoint();
		byte[] signed = LogCheckpointCanonical.SignedForm(checkpoint);

		LogCheckpoint[] changed =
		[
			checkpoint with { Sequence = 8 },
			checkpoint with { Kind = LogCheckpointKind.Retirement },
			checkpoint with { From = null },
			checkpoint with { To = checkpoint.To.AddSeconds(1) },
			checkpoint with { Partitions = [] },
			checkpoint with { Partitions = [checkpoint.Partitions[0] with { Name = "logs_2020_02" }] },
			checkpoint with { Partitions = [checkpoint.Partitions[0] with { Rows = 3 }] },
			checkpoint with { Partitions = [checkpoint.Partitions[0] with { Hash = "00" }] },
			checkpoint with { Partitions = [checkpoint.Partitions[0] with { CoveredRows = 1 }] },
			checkpoint with { Partitions = [checkpoint.Partitions[0] with { DifferingWindows = [3] }] },
			checkpoint with { PreviousHash = null },
			checkpoint with { FormatVersion = 2 },
			checkpoint with { KeyId = "other" },
		];

		Assert.All(changed, other => Assert.NotEqual(signed, LogCheckpointCanonical.SignedForm(other)));
		Assert.Equal(signed, LogCheckpointCanonical.SignedForm(checkpoint with { Signature = "other" }));
		Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(signed)), LogCheckpointCanonical.Hash(checkpoint));
	}

	[Fact]
	public async Task Signer_SignaturesVerifyWithTheKeyOfTheirIdOnlyAsync()
	{
		using ECDsa first = ECDsa.Create(ECCurve.NamedCurves.nistP384);
		using ECDsa second = ECDsa.Create(ECCurve.NamedCurves.nistP384);
		LogCheckpoint old = await LogCheckpointCanonical.SignAsync(Checkpoint(), new EcdsaLogCheckpointSigner(first), Token);
		LogCheckpoint rotated = await LogCheckpointCanonical.SignAsync(Checkpoint(), new EcdsaLogCheckpointSigner(second), Token);

		Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(first.ExportSubjectPublicKeyInfo())), old.KeyId);
		using LogCheckpointTrustedKeys both = new([first.ExportSubjectPublicKeyInfoPem(), second.ExportSubjectPublicKeyInfoPem()]);
		using LogCheckpointTrustedKeys one = new([second.ExportSubjectPublicKeyInfoPem()]);

		Assert.Equal((LogSignatureState.Valid, LogSignatureState.Valid), (both.Check(old), both.Check(rotated)));
		Assert.Equal((LogSignatureState.UnknownKey, LogSignatureState.Valid), (one.Check(old), one.Check(rotated)));
		Assert.Equal(LogSignatureState.Invalid, both.Check(old with { Sequence = 9 }));
		Assert.Equal(LogSignatureState.Invalid, both.Check(old with { Signature = "not base 64" }));
	}

	[Fact]
	public void Signer_AndTrustedKeys_RefuseOtherKeys()
	{
		using ECDsa small = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
		using ECDsa publicOnly = ECDsa.Create();
		publicOnly.ImportFromPem(key.ExportSubjectPublicKeyInfoPem());

		Assert.Throws<ArgumentException>(() => new EcdsaLogCheckpointSigner(small));
		Assert.Throws<ArgumentException>(() => new EcdsaLogCheckpointSigner(publicOnly));
		Assert.Throws<ArgumentException>(() => new LogCheckpointTrustedKeys([]));
		Assert.Throws<ArgumentException>(() => new LogCheckpointTrustedKeys(["nothing"]));
		Assert.Throws<ArgumentException>(() => new LogCheckpointTrustedKeys([small.ExportSubjectPublicKeyInfoPem()]));
	}

	[Fact]
	public async Task FilePublisher_AppendsOneLineEachAndReadsThemBackAsync()
	{
		string path = Path.Combine(Path.GetTempPath(), "checkpoints-" + Guid.NewGuid().ToString("N"));
		try
		{
			FileLogCheckpointPublisher publisher = new(path);
			Assert.Empty(await publisher.ReadAsync(Token));

			await publisher.PublishAsync(Checkpoint(), Token);
			// A write that was cut short.
			await File.AppendAllTextAsync(path, "{\"sequence\":8,\"ki", Token);
			await publisher.PublishAsync(Checkpoint() with { Sequence = 8 }, Token);
			IReadOnlyList<LogCheckpoint> read = await publisher.ReadAsync(Token);

			Assert.Equal([7L, 8L], read.Select(static checkpoint => checkpoint.Sequence));
			Assert.Equal(LogCheckpointCanonical.SignedForm(Checkpoint()), LogCheckpointCanonical.SignedForm(read[0]));
			Assert.Equal("c2ln", read[0].Signature);

			await File.AppendAllTextAsync(path, "not a checkpoint\n", Token);
			await Assert.ThrowsAsync<InvalidDataException>(() => publisher.ReadAsync(Token));
		}
		finally
		{
			File.Delete(path);
		}
	}

	private static LogRowImage Row() => new(_id, _id, _time, "Error", null, "", null, "déjà", new Dictionary<string, string?>(), _time, "writer");

	private static LogCheckpoint Checkpoint() => new()
	{
		Sequence = 7,
		Kind = LogCheckpointKind.Window,
		From = _time,
		To = _time.AddMinutes(15),
		Partitions = [new LogCheckpointPartition { Name = "logs_2020_01", Rows = 2, Hash = "ab" }],
		PreviousHash = "cd",
		FormatVersion = 1,
		KeyId = "key",
		Signature = "c2ln",
	};

	private static void Count(List<byte> bytes, int value)
	{
		byte[] buffer = new byte[4];
		BinaryPrimitives.WriteInt32BigEndian(buffer, value);
		bytes.AddRange(buffer);
	}

	private static void Number(List<byte> bytes, long value)
	{
		byte[] buffer = new byte[8];
		BinaryPrimitives.WriteInt64BigEndian(buffer, value);
		bytes.AddRange(buffer);
	}

	private static void Text(List<byte> bytes, string? value)
	{
		if (value is null)
		{
			Count(bytes, -1);
			return;
		}

		Count(bytes, Encoding.UTF8.GetByteCount(value));
		bytes.AddRange(Encoding.UTF8.GetBytes(value));
	}
}
