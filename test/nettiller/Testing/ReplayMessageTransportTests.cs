// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental message replay and endpoint test kit

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of the replay of typed messages: a recording written by the operation transcript through the file sink is read back and answers requests by operation and correlation.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReplayMessageTransportTests
{
	private const string OPERATION = "echo.get";

	private const string FAILED = "!failed";

	private const string PASSWORD = "canary-pass-4711";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Requests are answered by their correlation and content, whatever their order.</summary>
	[Fact]
	public async Task ReplyAsync_InAnotherOrder_AnswersEachRequestByItsCorrelation()
	{
		// Arrange
		ReplayMessageTransport replay = await ReplayAsync(ReplayMode.Strict, await RecordAsync(("c-1", "{\"q\":1}", "{\"a\":1}"), ("c-2", "{\"q\":2}", "{\"a\":2}")));

		// Act
		OperationPayload second = await replay.ReplyAsync(OPERATION, "c-2", Json("{\"q\":2}"), Ct);
		OperationPayload first = await replay.ReplyAsync(OPERATION, "c-1", Json("{ \"q\": 1 }"), Ct);

		// Assert
		Assert.Equal(("{\"a\":2}", "{\"a\":1}"), (second.Content, first.Content));
		Assert.Equal(PayloadFormat.Json, first.Format);
		Assert.Empty(replay.Mismatches);
	}

	/// <summary>Two equal requests in flight get the reply that belongs to their correlation.</summary>
	[Fact]
	public async Task ReplyAsync_WithInterleavedCorrelations_KeepsThemApart()
	{
		ReplayMessageTransport replay = await ReplayAsync(ReplayMode.Strict, await RecordAsync(("c-1", "{\"q\":1}", "{\"a\":1}"), ("c-2", "{\"q\":1}", "{\"a\":2}")));

		OperationPayload second = await replay.ReplyAsync(OPERATION, "c-2", Json("{\"q\":1}"), Ct);
		OperationPayload first = await replay.ReplyAsync(OPERATION, "c-1", Json("{\"q\":1}"), Ct);

		Assert.Equal(("{\"a\":2}", "{\"a\":1}"), (second.Content, first.Content));
	}

	/// <summary>A correlation that differs from the recorded one does not stop a request that matches.</summary>
	[Fact]
	public async Task ReplyAsync_WithAnotherMessageId_AnswersByContent()
	{
		ReplayMessageTransport replay = await ReplayAsync(ReplayMode.Strict, await RecordAsync(("c-1", "<rpc message-id=\"c-1\"><get/></rpc>", "<ok/>")));

		OperationPayload reply = await replay.ReplyAsync(OPERATION, "c-77", new OperationPayload(PayloadFormat.Xml, "<rpc message-id=\"c-77\"><get/></rpc>"), Ct);

		Assert.Equal((PayloadFormat.Xml, "<ok />"), (reply.Format, reply.Content));
	}

	/// <summary>A request that the recording does not hold fails a strict replay, with a fixed message.</summary>
	[Fact]
	public async Task ReplyAsync_StrictAndOutOfScript_Throws()
	{
		ReplayMessageTransport replay = await ReplayAsync(ReplayMode.Strict, await RecordAsync(("c-1", "{\"q\":1}", "{\"a\":1}")));

		ReplayMismatchException failure = await Assert.ThrowsAsync<ReplayMismatchException>(() => replay.ReplyAsync(OPERATION, "c-1", Json("{\"q\":2}"), Ct).AsTask());

		Assert.Equal((ReplayMode.Strict, "The replayed device was sent a message that the recording does not hold."), (failure.Mode, failure.Message));
		MessageReplayMismatch mismatch = Assert.Single(replay.Mismatches);
		Assert.Equal((OPERATION, "c-1", "{\"q\":1}", "{\"q\":2}"), (mismatch.Operation, mismatch.Correlation, mismatch.Expected, mismatch.Actual));
	}

	/// <summary>A lenient replay records the difference and answers when one recorded exchange of the operation is left, and fails otherwise.</summary>
	[Fact]
	public async Task ReplyAsync_TolerantAndOutOfScript_AnswersTheOnlyCandidate()
	{
		ReplayMessageTransport replay = await ReplayAsync(ReplayMode.Tolerant, await RecordAsync(("c-1", "{\"q\":1}", "{\"a\":1}")));

		OperationPayload reply = await replay.ReplyAsync(OPERATION, "c-1", Json("{\"q\":2}"), Ct);

		Assert.Equal("{\"a\":1}", reply.Content);
		_ = Assert.Single(replay.Mismatches);

		// The exchange is used up, so nothing is left to answer with.
		_ = await Assert.ThrowsAsync<ReplayMismatchException>(() => replay.ReplyAsync(OPERATION, "c-1", Json("{\"q\":1}"), Ct).AsTask());
		_ = await Assert.ThrowsAsync<ReplayMismatchException>(() => replay.ReplyAsync("echo.other", null, Json("{}"), Ct).AsTask());
		Assert.Equal(string.Empty, replay.Mismatches[^1].Expected);
	}

	/// <summary>A lenient replay does not guess between two candidates.</summary>
	[Fact]
	public async Task ReplyAsync_TolerantWithTwoCandidates_Throws()
	{
		ReplayMessageTransport replay = await ReplayAsync(ReplayMode.Tolerant, await RecordAsync(("c-1", "{\"q\":1}", "{\"a\":1}"), ("c-2", "{\"q\":2}", "{\"a\":2}")));

		ReplayMismatchException failure = await Assert.ThrowsAsync<ReplayMismatchException>(() => replay.ReplyAsync(OPERATION, "c-1", Json("{\"q\":3}"), Ct).AsTask());

		Assert.Equal(ReplayMode.Tolerant, failure.Mode);
	}

	/// <summary>No secret of the request reaches the text of a difference.</summary>
	[Fact]
	public async Task Mismatches_HoldNoSecret()
	{
		string recording = await RecordAsync(("c-1", "{\"q\":1}", "{\"a\":1}"));
		ReplayMessageTransport replay = await ReplayAsync(ReplayMode.Strict, recording, new SecretMasker(["token-canary-99"]));

		_ = await Assert.ThrowsAsync<ReplayMismatchException>(() => replay.ReplyAsync(OPERATION, "token-canary-99", Json($"{{\"password\":\"{PASSWORD}\",\"note\":\"token-canary-99\"}}"), Ct).AsTask());
		_ = await Assert.ThrowsAsync<ReplayMismatchException>(() => replay.ReplyAsync(OPERATION, null, Json($"{{\"password\":\"{PASSWORD}"), Ct).AsTask());

		Assert.All(replay.Mismatches, static mismatch =>
		{
			string text = JsonSerializer.Serialize(new[] { mismatch.Correlation, mismatch.Expected, mismatch.Actual });
			Assert.DoesNotContain(PASSWORD, text, StringComparison.Ordinal);
			Assert.DoesNotContain("token-canary-99", text, StringComparison.Ordinal);
		});
	}

	/// <summary>A recording that cannot be replayed is refused with a fixed message.</summary>
	/// <param name="problem">What is wrong with the recording.</param>
	/// <param name="message">The message of the refusal.</param>
	[Theory]
	[InlineData("cli", "The recording is not a session of typed messages, so it cannot answer messages.")]
	[InlineData("empty", "The recording holds no entry, so there is nothing to replay.")]
	[InlineData("truncated", "The recording ended at its size limit, so the end of the session is missing and it cannot be replayed.")]
	[InlineData("cut", "The recording holds a text that was cut when it was written, so it cannot be replayed.")]
	[InlineData("withheld", "The recording holds a message whose body was not recorded, so it cannot be replayed.")]
	[InlineData("large", "The recording is larger than a replay reads.")]
	[InlineData("binary", "The recording is not UTF-8 text.")]
	public async Task FromTranscriptAsync_ARecordingThatCannotBeReplayed_IsRefused(string problem, string message)
	{
		// Arrange
		string recording = await RecordAsync(("c-1", "{\"q\":1}", "{\"a\":1}"));
		string[] lines = recording.Split('\n', StringSplitOptions.RemoveEmptyEntries);
		byte[] bytes = problem switch
		{
			"cli" => Encoding.UTF8.GetBytes(Regex.Replace(recording, "\"[oc]\":\"[^\"]*\",", string.Empty).Replace("\"kind\":\"rpc\"", "\"kind\":\"cli\"", StringComparison.Ordinal).Replace("transcript/2", "transcript/1", StringComparison.Ordinal)),
			"empty" => Encoding.UTF8.GetBytes(lines[0] + "\n"),
			"truncated" => Encoding.UTF8.GetBytes(recording + "{\"end\":\"size-limit\"}\n"),
			"cut" => Encoding.UTF8.GetBytes(Regex.Replace(recording, "(\"x\":\"(?:[^\"\\\\]|\\\\.)*\")", "$1,\"cut\":5000")),
			"withheld" => Encoding.UTF8.GetBytes(recording.Replace("{\\u0022a\\u0022:1}", "[payload withheld: 7 bytes]", StringComparison.Ordinal).Replace("{\\\"a\\\":1}", "[payload withheld: 7 bytes]", StringComparison.Ordinal)),
			"large" => new byte[(16 * 1024 * 1024) + 1],
			_ => [0xff, 0xfe, 0x80],
		};
		using MemoryStream stream = new(bytes);

		// Act
		InvalidDataException refusal = await Assert.ThrowsAsync<InvalidDataException>(() => ReplayMessageTransport.FromTranscriptAsync(stream, ReplayMode.Strict, cancellationToken: Ct).AsTask());

		// Assert
		Assert.Equal(message, refusal.Message);
	}

	/// <summary>Replies of any form are answered, also without a correlation, and a request that failed is no exchange.</summary>
	[Fact]
	public async Task ReplyAsync_WithoutCorrelationOrBody_AnswersTheRecordedText()
	{
		ReplayMessageTransport replay = await ReplayAsync(ReplayMode.Strict, await RecordAsync((null, "{\"q\":1}", "plain"), (null, "{\"q\":2}", string.Empty), ("c-3", "{\"q\":3}", FAILED)));

		OperationPayload text = await replay.ReplyAsync(OPERATION, null, Json("{\"q\":1}"), Ct);
		OperationPayload empty = await replay.ReplyAsync(OPERATION, null, Json("{\"q\":2}"), Ct);

		Assert.Equal((PayloadFormat.Text, "plain", PayloadFormat.Text, string.Empty), (text.Format, text.Content, empty.Format, empty.Content));
		_ = await Assert.ThrowsAsync<ReplayMismatchException>(() => replay.ReplyAsync(OPERATION, "c-3", Json("{\"q\":3}"), Ct).AsTask());
	}

	/// <summary>A long correlation is cut where a recording cuts it, never between the halves of a character.</summary>
	[Fact]
	public async Task Mismatches_CutALongCorrelationBetweenCharacters()
	{
		ReplayMessageTransport replay = await ReplayAsync(ReplayMode.Strict, await RecordAsync(("c-1", "{\"q\":1}", "{\"a\":1}")));

		_ = await Assert.ThrowsAsync<ReplayMismatchException>(() => replay.ReplyAsync(OPERATION, new string('c', 127) + "\U0001F600tail", Json("{}"), Ct).AsTask());

		Assert.Equal(new string('c', 127), Assert.Single(replay.Mismatches).Correlation);
	}

	/// <summary>The recording wrapper needs a transcript, a function, an operation and a request.</summary>
	[Fact]
	public async Task RecordingMessageExchange_ChecksItsArguments()
	{
		static ValueTask<OperationPayload> Echo(string operation, string? correlation, OperationPayload request, CancellationToken token) => ValueTask.FromResult(request);
		RecordingMessageExchange recorder = new(new NoTranscript(), Echo);

		_ = Assert.Throws<ArgumentNullException>(static () => new RecordingMessageExchange(null!, Echo));
		_ = Assert.Throws<ArgumentNullException>(static () => new RecordingMessageExchange(new NoTranscript(), null!));
		_ = await Assert.ThrowsAsync<ArgumentException>(() => recorder.ExchangeAsync(" ", null, Json("{}"), Ct).AsTask());
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => recorder.ExchangeAsync(OPERATION, null, null!, Ct).AsTask());
	}

	/// <summary>The arguments are checked, and a fuzzy replay is not a mode of typed messages.</summary>
	[Fact]
	public async Task Arguments_AreChecked()
	{
		string recording = await RecordAsync(("c-1", "{\"q\":1}", "{\"a\":1}"));
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(recording));
		ReplayMessageTransport replay = await ReplayAsync(ReplayMode.Strict, recording);

		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => ReplayMessageTransport.FromTranscriptAsync(null!, ReplayMode.Strict, cancellationToken: Ct).AsTask());
		_ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ReplayMessageTransport.FromTranscriptAsync(stream, ReplayMode.Fuzzy, cancellationToken: Ct).AsTask());
		_ = await Assert.ThrowsAsync<ArgumentException>(() => replay.ReplyAsync(" ", null, Json("{}"), Ct).AsTask());
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => replay.ReplyAsync(OPERATION, null, null!, Ct).AsTask());
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => replay.ReplyAsync(OPERATION, null, Json("{}"), new CancellationToken(canceled: true)).AsTask());
	}

	private static OperationPayload Json(string text) => new(PayloadFormat.Json, text);

	private static async Task<ReplayMessageTransport> ReplayAsync(ReplayMode mode, string recording, SecretMasker? masker = null)
	{
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(recording));
		return await ReplayMessageTransport.FromTranscriptAsync(stream, mode, masker: masker, cancellationToken: Ct);
	}

	// Records the exchanges through the recording wrapper, the operation transcript and the file sink, and returns the file.
	private static async Task<string> RecordAsync(params (string? Correlation, string Request, string Reply)[] exchanges)
	{
		DirectoryInfo directory = Directory.CreateTempSubdirectory("nettiller-replay-");
		try
		{
			ServiceCollection services = new();
			_ = services.AddNetTiller(options => { options.DeviceType = "generic"; options.SessionLogDirectory = directory.FullName; });
			await using (ServiceProvider provider = services.BuildServiceProvider())
			{
				InMemoryEndpointDevice device = new InMemoryEndpointDevice().Reply(static _ => true, "unused");
				DeviceEndpointRequest request = new()
				{
					Target = new DeviceTarget("replay.example") { Credentials = new DeviceCredentials { Token = "token-fake" }, DeviceKey = "replay.example" },
					Descriptor = new DeviceEndpointDescriptor { Key = "echo", DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Token, PayloadRedaction = true },
					Connect = device.ConnectAsync,
				};
				DeviceOperationSpec spec = new() { Name = OPERATION, Access = DeviceOperationAccess.Read, Summary = "echo get" };

				_ = await provider.GetRequiredService<IDeviceOperationRunner>().RunAsync<bool>(
					request,
					spec,
					async (scope, token) =>
					{
						foreach ((string? correlation, string asked, string reply) in exchanges)
						{
							if (reply == FAILED)
							{
								scope.Transcript.Record(TranscriptDirection.Write, Json(asked), correlation);
								scope.Transcript.RecordError(correlation!, NetTillerFailureKind.ConnectFailed);
								continue;
							}

							RecordingMessageExchange recorder = new(scope.Transcript, (_, _, _, _) => ValueTask.FromResult(new OperationPayload(FormatOf(reply), reply)));
							_ = await recorder.ExchangeAsync(OPERATION, correlation, new OperationPayload(FormatOf(asked), asked), token);
						}

						return true;
					},
					Ct);
			}

			return await File.ReadAllTextAsync(Assert.Single(directory.GetFiles()).FullName, Ct);
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	private static PayloadFormat FormatOf(string text) => text switch
	{
		['<', ..] => PayloadFormat.Xml,
		['{', ..] => PayloadFormat.Json,
		_ => PayloadFormat.Text,
	};

	private sealed class NoTranscript : IOperationTranscript
	{
		public bool IsRecording => false;

		public void Record(TranscriptDirection direction, OperationPayload payload, string? correlation = null)
		{
		}

		public void RecordError(string correlation, NetTillerFailureKind kind)
		{
		}
	}
}
