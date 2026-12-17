// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

public sealed partial class RecordingTransportTests
{
	/// <summary>
	/// Verifies that a read returns the text of the wrapped transport as it is, secret included, and that what is recorded is the same text with the secret masked, stamped with the time of the read.
	/// </summary>
	[Fact]
	public async Task ReadAvailable_ReturnsTheRealTextAndRecordsItMasked()
	{
		// Arrange
		ManualTimeProvider time = new();
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		string text = "Password: " + SECRET + "\r\nrouter#";
		string returned = string.Empty;

		// Act
		await RecordAsync(inner, [SECRET], transcript, time, async transport =>
		{
			time.Advance(TimeSpan.FromSeconds(1.5));
			inner.Enqueue(text);
			returned = transport.ReadAvailable();
			time.Advance(TimeSpan.FromSeconds(1));
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal("Password: hunter2-password\r\nrouter#", returned);
		Assert.Equal([Read(1.5, "Password: ********\r\nrouter#"), Close(2.5)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a read that returns nothing records nothing.
	/// </summary>
	[Fact]
	public async Task ReadAvailable_OfNothing_RecordsNoRead()
	{
		// Arrange
		MemoryTranscript transcript = new();
		string returned = "unset";

		// Act
		await RecordAsync(new TransportDouble(), [SECRET], transcript, new ManualTimeProvider(), async transport =>
		{
			returned = transport.ReadAvailable();
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal(string.Empty, returned);
		Assert.Equal([Close(0)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a masker that holds no secret records the text as it is.
	/// </summary>
	[Fact]
	public async Task ReadAvailable_WithAMaskerOfNoSecret_RecordsTheTextUnchanged()
	{
		// Arrange
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		inner.Enqueue("show version\r\nrouter#");

		// Act
		await RecordAsync(inner, [], transcript, new ManualTimeProvider(), async transport =>
		{
			_ = transport.ReadAvailable();
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal([Read(0, "show version\r\nrouter#"), Close(0)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a secret that two reads cut in two is recorded masked whole: the first part of the secret is not released with the first read, and the entries are the ones of the reads, the second holding the mask.
	/// </summary>
	[Fact]
	public async Task ReadAvailable_OfASecretCutByAReadBoundary_RecordsNoFragmentOfIt()
	{
		// Arrange
		ManualTimeProvider time = new();
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		string[] returned = new string[2];

		// Act
		await RecordAsync(inner, [SECRET], transcript, time, async transport =>
		{
			inner.Enqueue("Password: hunter2-pa");
			returned[0] = transport.ReadAvailable();
			time.Advance(TimeSpan.FromSeconds(2));
			inner.Enqueue("ssword\r\nrouter#");
			returned[1] = transport.ReadAvailable();
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal(["Password: hunter2-pa", "ssword\r\nrouter#"], returned);
		Assert.Equal([Read(0, "Password: "), Read(2, "********\r\nrouter#"), Close(2)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a read that is held back whole, because all of it could still be the beginning of a secret, records nothing for itself: the entry that follows holds the mask, and no empty entry stands between.
	/// </summary>
	[Fact]
	public async Task ReadAvailable_OfAReadThatIsHeldWhole_RecordsNothingForIt()
	{
		// Arrange
		ManualTimeProvider time = new();
		MemoryTranscript transcript = new();
		TransportDouble inner = new();

		// Act
		await RecordAsync(inner, [SECRET], transcript, time, async transport =>
		{
			inner.Enqueue("hunter2-pa");
			_ = transport.ReadAvailable();
			time.Advance(TimeSpan.FromSeconds(1));
			inner.Enqueue("ssword");
			_ = transport.ReadAvailable();
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal([Read(1, "********"), Close(1)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a read is not refused for a short secret that runs on into the held end: the character that follows makes it part of a word, so it is no secret there.
	/// </summary>
	[Fact]
	public async Task ReadAvailable_OfAShortSecretThatRunsIntoTheHeldEnd_IsNotRefused()
	{
		// Arrange
		MemoryTranscript transcript = new();
		TransportDouble inner = new();

		// Act
		await RecordAsync(inner, ["cisco", "admin12345"], transcript, new ManualTimeProvider(), async transport =>
		{
			inner.Enqueue("x ciscoa");
			_ = transport.ReadAvailable();
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal([Read(0, "x cisco"), Read(0, "********"), Close(0)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a read is still refused when the mask and the text behind it spell a secret, although more of the read is held.
	/// </summary>
	[Fact]
	public async Task ReadAvailable_OfASecretSpelledByTheMaskInFrontOfTheHeldEnd_IsRefused()
	{
		// Arrange
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		Exception? refused = null;

		// Act
		await RecordAsync(inner, ["*zz", "longsecret", "q-secret"], transcript, new ManualTimeProvider(), async transport =>
		{
			inner.Enqueue("longsecretzzq");
			refused = Record.Exception(() => transport.ReadAvailable());
			await Task.CompletedTask;
		});

		// Assert
		_ = Assert.IsType<DeviceUnsupportedException>(refused);
	}

	/// <summary>
	/// Verifies that the end of a read that could still have been the beginning of a secret is recorded masked, whole, when the transport is disposed, and not released as it was.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WithAHeldEnding_RecordsItMaskedWhole()
	{
		// Arrange
		ManualTimeProvider time = new();
		MemoryTranscript transcript = new();
		TransportDouble inner = new();

		// Act
		await RecordAsync(inner, [SECRET], transcript, time, async transport =>
		{
			inner.Enqueue("Password: hunter2-pa");
			_ = transport.ReadAvailable();
			time.Advance(TimeSpan.FromSeconds(3));
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal([Read(0, "Password: "), Read(3, "********"), Close(3)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that the held end of a read is not recorded as the mask when the mask cannot hide it: a secret that is the mask itself is put back by the masking, so the end that could have been its beginning is dropped at the close.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WithAHeldEndingThatTheMaskCannotHide_DropsIt()
	{
		// Arrange
		MemoryTranscript transcript = new();
		TransportDouble inner = new();

		// Act
		await RecordAsync(inner, ["********"], transcript, new ManualTimeProvider(), async transport =>
		{
			inner.Enqueue("x ******");
			_ = transport.ReadAvailable();
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal([Read(0, "x "), Close(0)], transcript.Entries);
	}
}
