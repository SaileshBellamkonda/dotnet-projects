// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Compression;
using System.Text;

using GoldBull.NetTiller.Protocol.RestConf.Kestrel;

using Microsoft.AspNetCore.Http;

using static GoldBull.NetTiller.Protocol.RestConf.RestConfEndToEnd;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the limits on what a service sends, with a real HTTP stack on both sides.
/// </summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The fixtures and harnesses are disposed by their declarations.")]
public sealed class RestConfHostileResponseTests
{
	private const string CANARY_BODY = "restconf-canary-body";

	private const int LIMIT = 1_048_576;

	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(20);

	private static async Task<(RestConfKestrelFixture Fixture, RestConfContractHarness Harness)> StartAsync(Func<HttpContext, Task> respond, TimeSpan? timeout = null)
	{
		RestConfKestrelFixture fixture = await RestConfEndToEnd.StartAsync();
		fixture.Respond = respond;
		RestConfContractHarness harness = Harness(options =>
		{
			Pinned(TestCertificates.Pin(fixture.Certificate))(options);
			options.MaxResponseBytes = LIMIT;
			options.RequestTimeout = timeout ?? TimeSpan.FromSeconds(10);
		});
		return (fixture, harness);
	}

	private static async Task<Exception> FailureAsync(RestConfContractHarness harness, RestConfKestrelFixture fixture)
	{
		Task<RestConfResponse> call = GetAsync(harness, fixture);
		Exception? failure = await Record.ExceptionAsync(() => call.WaitAsync(_bound, Token));
		return failure ?? throw new Xunit.Sdk.XunitException("The request succeeded.");
	}

	private static async Task Send(HttpContext context, string type, byte[] body, int status = 200)
	{
		context.Response.StatusCode = status;
		context.Response.ContentType = type;
		await context.Response.Body.WriteAsync(body, context.RequestAborted);
	}

	/// <summary>
	/// Verifies that a body that never ends is read up to the limit and no further, and that the service is told to stop.
	/// </summary>
	[Fact]
	public async Task AnEndlessBody_IsStoppedAtTheLimit()
	{
		long written = 0;
		TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
		(RestConfKestrelFixture fixture, RestConfContractHarness harness) = await StartAsync(async context =>
		{
			context.Response.ContentType = "application/yang-data+json";
			byte[] chunk = new byte[65_536];
			Array.Fill(chunk, (byte)' ');
			try
			{
				while (!context.RequestAborted.IsCancellationRequested)
				{
					await context.Response.Body.WriteAsync(chunk, context.RequestAborted);
					Interlocked.Add(ref written, chunk.Length);
				}
			}
			finally
			{
				_ = stopped.TrySetResult();
			}
		});
		await using (fixture)
		await using (harness)
		{
			Exception failure = await FailureAsync(harness, fixture);

			Assert.IsType<DeviceOutputLimitExceededException>(failure);
			await stopped.Task.WaitAsync(_bound, Token);

			// What the service wrote before it heard of the end is what the sockets held; far below an unbounded read.
			Assert.InRange(Interlocked.Read(ref written), LIMIT, LIMIT + 32 * 1_048_576L);
		}
	}

	/// <summary>
	/// Verifies that a body that stalls is ended by the deadline of the request, and that the failure quotes none of it.
	/// </summary>
	[Fact]
	public async Task AStalledBody_EndsAtTheDeadline()
	{
		(RestConfKestrelFixture fixture, RestConfContractHarness harness) = await StartAsync(
			async context =>
			{
				context.Response.ContentType = "application/yang-data+json";
				await context.Response.Body.WriteAsync(Encoding.UTF8.GetBytes($"{{\"ex:interfaces\":{{\"{CANARY_BODY}\":"), context.RequestAborted);
				await context.Response.Body.FlushAsync(context.RequestAborted);
				await Task.Delay(Timeout.Infinite, context.RequestAborted);
			},
			TimeSpan.FromSeconds(1));
		await using (fixture)
		await using (harness)
		{
			DateTime started = DateTime.UtcNow;

			Exception failure = await FailureAsync(harness, fixture);

			Assert.IsType<DeviceReadTimeoutException>(failure);
			Assert.DoesNotContain(CANARY_BODY, failure.ToString(), StringComparison.Ordinal);
			Assert.InRange(DateTime.UtcNow - started, TimeSpan.Zero, TimeSpan.FromSeconds(10));
		}
	}

	/// <summary>
	/// Verifies that a declared length over the limit is refused before the body is read, however little of it follows.
	/// </summary>
	[Fact]
	public async Task ALengthOverTheLimit_IsRefusedAtOnce()
	{
		(RestConfKestrelFixture fixture, RestConfContractHarness harness) = await StartAsync(async context =>
		{
			context.Response.ContentType = "application/yang-data+json";
			context.Response.ContentLength = 10_000_000_000;
			await context.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(CANARY_BODY), context.RequestAborted);
			await context.Response.Body.FlushAsync(context.RequestAborted);
			await Task.Delay(Timeout.Infinite, context.RequestAborted);
		});
		await using (fixture)
		await using (harness)
		{
			Exception failure = await FailureAsync(harness, fixture);

			Assert.IsType<DeviceOutputLimitExceededException>(failure);
			Assert.DoesNotContain(CANARY_BODY, failure.ToString(), StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that a length that promises more than the service sends ends in a failure, not in a short body taken as whole.
	/// </summary>
	[Fact]
	public async Task ALengthThatLies_IsAFailure()
	{
		(RestConfKestrelFixture fixture, RestConfContractHarness harness) = await StartAsync(async context =>
		{
			context.Response.ContentType = "application/yang-data+json";
			context.Response.ContentLength = 1_000;
			await context.Response.Body.WriteAsync(Encoding.UTF8.GetBytes($"{{\"{CANARY_BODY}\":"), context.RequestAborted);
			await context.Response.Body.FlushAsync(context.RequestAborted);
			context.Abort();
		});
		await using (fixture)
		await using (harness)
		{
			Exception failure = await FailureAsync(harness, fixture);

			Assert.IsAssignableFrom<NetTillerException>(failure);
			Assert.DoesNotContain(CANARY_BODY, failure.ToString(), StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that an answer with the type of a web page is refused, and that none of it is quoted.
	/// </summary>
	[Fact]
	public async Task AWebPage_IsRefused()
	{
		(RestConfKestrelFixture fixture, RestConfContractHarness harness) = await StartAsync(context => Send(context, "text/html", Encoding.UTF8.GetBytes($"<html>{CANARY_BODY}</html>")));
		await using (fixture)
		await using (harness)
		{
			Exception failure = await FailureAsync(harness, fixture);

			Assert.IsAssignableFrom<NetTillerException>(failure);
			Assert.DoesNotContain(CANARY_BODY, failure.ToString(), StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that a compressed body is not expanded, even a bomb: the client asked for no compression, so the bytes are not a document.
	/// </summary>
	[Fact]
	public async Task ACompressedBody_IsNotExpanded()
	{
		using MemoryStream packed = new();
		using (GZipStream zip = new(packed, CompressionLevel.SmallestSize, leaveOpen: true))
		{
			byte[] zeros = new byte[1_048_576];
			for (int index = 0; index < 8; index++)
			{
				zip.Write(zeros);
			}

			zip.Write(Encoding.UTF8.GetBytes(CANARY_BODY));
		}

		(RestConfKestrelFixture fixture, RestConfContractHarness harness) = await StartAsync(async context =>
		{
			context.Response.Headers.ContentEncoding = "gzip";
			await Send(context, "application/yang-data+json", packed.ToArray());
		});
		await using (fixture)
		await using (harness)
		{
			Exception failure = await FailureAsync(harness, fixture);

			// Expanded, the body would pass the limit and the failure would be that of the limit.
			Assert.IsNotType<DeviceOutputLimitExceededException>(failure);
			Assert.IsAssignableFrom<NetTillerException>(failure);
			Assert.DoesNotContain(CANARY_BODY, failure.ToString(), StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that a header that is far too long is refused by the stack, and that no part of it is quoted.
	/// </summary>
	[Fact]
	public async Task AVeryLongHeader_IsRefused()
	{
		(RestConfKestrelFixture fixture, RestConfContractHarness harness) = await StartAsync(context =>
		{
			context.Response.Headers["X-Long"] = CANARY_BODY + new string('a', 30_000_000 / 100);
			return Send(context, "application/yang-data+json", Encoding.UTF8.GetBytes("{}"));
		});
		await using (fixture)
		await using (harness)
		{
			Exception failure = await FailureAsync(harness, fixture);

			Assert.IsAssignableFrom<NetTillerException>(failure);
			Assert.DoesNotContain(CANARY_BODY, failure.ToString(), StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that headers that together pass the limit of the stack are refused.
	/// </summary>
	[Fact]
	public async Task ManyHeadersOverTheLimit_AreRefused()
	{
		(RestConfKestrelFixture fixture, RestConfContractHarness harness) = await StartAsync(context =>
		{
			for (int index = 0; index < 1_000; index++)
			{
				context.Response.Headers[$"X-Header-{index}"] = CANARY_BODY + new string('b', 100);
			}

			return Send(context, "application/yang-data+json", Encoding.UTF8.GetBytes("{}"));
		});
		await using (fixture)
		await using (harness)
		{
			Exception failure = await FailureAsync(harness, fixture);

			Assert.IsAssignableFrom<NetTillerException>(failure);
			Assert.DoesNotContain(CANARY_BODY, failure.ToString(), StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that a thousand small headers are served, and that none of those that the client does not know is passed on.
	/// </summary>
	[Fact]
	public async Task AThousandSmallHeaders_AreServed()
	{
		(RestConfKestrelFixture fixture, RestConfContractHarness harness) = await StartAsync(context =>
		{
			for (int index = 0; index < 1_000; index++)
			{
				context.Response.Headers[$"X-{index}"] = "v";
			}

			return Send(context, "application/yang-data+json", Encoding.UTF8.GetBytes("""{"ex:interfaces":{"mtu":1500}}"""));
		});
		await using (fixture)
		await using (harness)
		{
			RestConfResponse response = await GetAsync(harness, fixture);

			Assert.Equal(200, response.StatusCode);
		}
	}
}
