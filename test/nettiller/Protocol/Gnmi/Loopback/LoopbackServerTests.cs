// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

using Google.Protobuf;

using Grpc.Core;
using Grpc.Net.Client;

namespace GoldBull.NetTiller.Protocol.Gnmi.Loopback;

/// <summary>
/// Tests of the in-process gNMI device, with the raw generated client: it answers over TLS, records what reaches it, follows its script and lets nothing listen after it is disposed.
/// </summary>
public sealed class LoopbackServerTests
{
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(20);

	private static DateTime Deadline => DateTime.UtcNow + _bound;

	private static async Task<global::Gnmi.CapabilityResponse> CapabilitiesAsync(GrpcChannel channel, DateTime? deadline = null) =>
		await new global::Gnmi.gNMI.gNMIClient(channel).CapabilitiesAsync(new global::Gnmi.CapabilityRequest(), deadline: deadline ?? Deadline, cancellationToken: TestContext.Current.CancellationToken);

	private static global::Gnmi.GetRequest HostnameRequest() => new()
	{
		Path = { new global::Gnmi.Path { Elem = { new global::Gnmi.PathElem { Name = "system" }, new global::Gnmi.PathElem { Name = "config" }, new global::Gnmi.PathElem { Name = "hostname" } } } },
		Encoding = global::Gnmi.Encoding.JsonIetf,
	};

	/// <summary>
	/// The device answers over TLS to a client that pins its certificate, and records the call, its connection and its request.
	/// </summary>
	[Fact]
	public async Task Capabilities_ShouldAnswerAndBeRecorded()
	{
		await using GnmiLoopbackServer server = await GnmiLoopbackServer.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		using GrpcChannel channel = server.CreateChannel();

		global::Gnmi.CapabilityResponse response = await CapabilitiesAsync(channel);

		Assert.Equal("0.10.0", response.GNMIVersion);
		Assert.Contains(global::Gnmi.Encoding.JsonIetf, response.SupportedEncodings);
		RecordedCall call = Assert.Single(server.Recorder.Calls);
		Assert.Equal(LoopbackMethods.CAPABILITIES, call.Method);
		Assert.Null(call.ClientCertificateThumbprint);
		Assert.IsType<global::Gnmi.CapabilityRequest>(Assert.Single(server.Recorder.Messages).Message);
		Assert.Equal(1, server.Recorder.RequestsSeen);
		Assert.Equal(1, server.Recorder.ConnectionsOpened);
		Assert.True(server.Recorder.BytesReceived > 0);
	}

	/// <summary>
	/// A client that does not accept the certificate sends nothing.
	/// </summary>
	[Fact]
	public async Task Call_ShouldSendNothing_WhenTheClientRefusesTheCertificate()
	{
		await using GnmiLoopbackServer server = await GnmiLoopbackServer.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		using LoopbackCertificates other = new();
		using GrpcChannel channel = server.CreateChannel(trusted: other.Server);

		_ = await Assert.ThrowsAsync<RpcException>(() => CapabilitiesAsync(channel));

		Assert.Empty(server.Recorder.Calls);
		Assert.Equal(0L, server.Recorder.BytesReceived);
	}

	/// <summary>
	/// A get answers the value of the path, and the metadata of the client is recorded.
	/// </summary>
	[Fact]
	public async Task Get_ShouldAnswerTheValueAndRecordTheMetadata()
	{
		await using GnmiLoopbackServer server = await GnmiLoopbackServer.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		using GrpcChannel channel = server.CreateChannel();
		Metadata metadata = new() { { "username", "lab" }, { "password", "lab-password" } };

		global::Gnmi.GetResponse response = await new global::Gnmi.gNMI.gNMIClient(channel).GetAsync(HostnameRequest(), metadata, Deadline, TestContext.Current.CancellationToken);

		global::Gnmi.Update update = Assert.Single(Assert.Single(response.Notification).Update);
		Assert.Equal("\"r1\"", update.Val.JsonIetfVal.ToStringUtf8());
		RecordedCall call = Assert.Single(server.Recorder.Calls);
		Assert.Contains(new KeyValuePair<string, string>("username", "lab"), call.Metadata);
		Assert.Contains(new KeyValuePair<string, string>("password", "lab-password"), call.Metadata);
		Assert.Equal(HostnameRequest(), Assert.Single(server.Recorder.Messages).Message);
	}

	/// <summary>
	/// A device that demands a client certificate refuses a client without one and records the thumbprint of the one it accepts.
	/// </summary>
	[Fact]
	public async Task ClientCertificate_ShouldBeDemanded_WhenTheOptionIsSet()
	{
		await using GnmiLoopbackServer server = await GnmiLoopbackServer.StartAsync(new GnmiLoopbackOptions { RequireClientCertificate = true }, TestContext.Current.CancellationToken);

		using (GrpcChannel bare = server.CreateChannel())
		{
			_ = await Assert.ThrowsAsync<RpcException>(() => CapabilitiesAsync(bare));
		}

		Assert.Empty(server.Recorder.Calls);

		using GrpcChannel channel = server.CreateChannel(client: server.Certificates.Client);
		_ = await CapabilitiesAsync(channel);

		Assert.Equal(server.Certificates.Client.Thumbprint, Assert.Single(server.Recorder.Calls).ClientCertificateThumbprint);
	}

	/// <summary>
	/// A scripted status, with its trailers, answers one call and leaves the next one to the device.
	/// </summary>
	[Fact]
	public async Task ScriptedStatus_ShouldAnswerOneCall()
	{
		await using GnmiLoopbackServer server = await GnmiLoopbackServer.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		using GrpcChannel channel = server.CreateChannel();
		server.Replies.Enqueue(LoopbackMethods.CAPABILITIES, new ScriptedReply { Status = new Status(StatusCode.PermissionDenied, "not for this user"), Trailers = new Metadata { { "grpc-status-details-bin", [1, 2, 3] } } });

		RpcException refused = await Assert.ThrowsAsync<RpcException>(() => CapabilitiesAsync(channel));
		_ = await CapabilitiesAsync(channel);

		Assert.Equal(StatusCode.PermissionDenied, refused.StatusCode);
		Assert.Equal("not for this user", refused.Status.Detail);
		Assert.Equal([1, 2, 3], refused.Trailers.GetValueBytes("grpc-status-details-bin"));
	}

	/// <summary>
	/// A slow reply runs into the deadline of the client, and the device still stops.
	/// </summary>
	[Fact]
	public async Task ScriptedDelay_ShouldOutlastTheDeadline()
	{
		await using GnmiLoopbackServer server = await GnmiLoopbackServer.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		using GrpcChannel channel = server.CreateChannel();
		server.Replies.Enqueue(LoopbackMethods.CAPABILITIES, new ScriptedReply { Delay = TimeSpan.FromMinutes(5) });

		RpcException late = await Assert.ThrowsAsync<RpcException>(() => CapabilitiesAsync(channel, DateTime.UtcNow.AddSeconds(1)));

		Assert.Equal(StatusCode.DeadlineExceeded, late.StatusCode);
	}

	/// <summary>
	/// A connection that the device cuts, a reply that is not the message of the method and a reply above the size the client takes all fail the call.
	/// </summary>
	[Fact]
	public async Task ScriptedFaults_ShouldFailTheCall()
	{
		await using GnmiLoopbackServer server = await GnmiLoopbackServer.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		using GrpcChannel channel = server.CreateChannel();

		server.Replies.Enqueue(LoopbackMethods.CAPABILITIES, new ScriptedReply { Abort = true });
		_ = await Assert.ThrowsAsync<RpcException>(() => CapabilitiesAsync(channel));

		// Field 1, length delimited, with a length that the message does not have.
		server.Replies.Enqueue(LoopbackMethods.CAPABILITIES, new ScriptedReply { RawMessage = new byte[] { 0x0a, 0x7f } });
		RpcException malformed = await Assert.ThrowsAsync<RpcException>(() => CapabilitiesAsync(channel));

		server.Replies.Enqueue(LoopbackMethods.CAPABILITIES, new ScriptedReply { Message = new global::Gnmi.CapabilityResponse { GNMIVersion = new string('x', 5 * 1024 * 1024) } });
		RpcException oversized = await Assert.ThrowsAsync<RpcException>(() => CapabilitiesAsync(channel));

		// The raw client calls an unreadable reply Unavailable, the status of a lost connection; the cause tells them apart.
		_ = Assert.IsType<InvalidProtocolBufferException>(malformed.Status.DebugException);
		Assert.Equal(StatusCode.ResourceExhausted, oversized.StatusCode);
		Assert.Equal(3, server.Recorder.RequestsSeen);
	}

	/// <summary>
	/// A service of gNOI is served; a method without a script answers that it is not implemented, and a scripted reply is sent.
	/// </summary>
	[Fact]
	public async Task GnoiSystemTime_ShouldAnswerItsScript()
	{
		await using GnmiLoopbackServer server = await GnmiLoopbackServer.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		using GrpcChannel channel = server.CreateChannel();
		global::Gnoi.System.System.SystemClient client = new(channel);

		RpcException unscripted = await Assert.ThrowsAsync<RpcException>(async () => _ = await client.TimeAsync(new global::Gnoi.System.TimeRequest(), deadline: Deadline, cancellationToken: TestContext.Current.CancellationToken));
		server.Replies.Enqueue(LoopbackMethods.SYSTEM_TIME, new ScriptedReply { Message = new global::Gnoi.System.TimeResponse { Time = 42 } });
		global::Gnoi.System.TimeResponse time = await client.TimeAsync(new global::Gnoi.System.TimeRequest(), deadline: Deadline, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(StatusCode.Unimplemented, unscripted.StatusCode);
		Assert.Equal(42UL, time.Time);
	}

	/// <summary>
	/// A message of a request stream is recorded and counts as a request of its own, so that a message on an open call is noticed.
	/// </summary>
	[Fact]
	public async Task StreamedMessage_ShouldBeRecordedAndCounted()
	{
		await using GnmiLoopbackServer server = await GnmiLoopbackServer.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		using GrpcChannel channel = server.CreateChannel();
		global::Gnmi.SubscribeRequest request = new() { Subscribe = new global::Gnmi.SubscriptionList { Mode = global::Gnmi.SubscriptionList.Types.Mode.Once } };

		using AsyncDuplexStreamingCall<global::Gnmi.SubscribeRequest, global::Gnmi.SubscribeResponse> call = new global::Gnmi.gNMI.gNMIClient(channel).Subscribe(deadline: Deadline, cancellationToken: TestContext.Current.CancellationToken);
		await call.RequestStream.WriteAsync(request, TestContext.Current.CancellationToken);
		await call.RequestStream.CompleteAsync();
		RpcException refused = await Assert.ThrowsAsync<RpcException>(() => call.ResponseStream.MoveNext(TestContext.Current.CancellationToken));

		Assert.Equal(StatusCode.Unimplemented, refused.StatusCode);
		Assert.Equal(request, Assert.Single(server.Recorder.Messages).Message);
		Assert.Equal(2, server.Recorder.RequestsSeen);
		Assert.True(server.Recorder.BytesReceived > LoopbackMethods.SUBSCRIBE.Length);
	}

	/// <summary>
	/// Nothing listens on the port of a disposed device.
	/// </summary>
	[Fact]
	public async Task Dispose_ShouldStopListening()
	{
		GnmiLoopbackServer server = await GnmiLoopbackServer.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		int port = server.Port;

		await server.DisposeAsync();

		using Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		_ = await Assert.ThrowsAsync<SocketException>(async () => await socket.ConnectAsync(IPAddress.Loopback, port, TestContext.Current.CancellationToken));
	}
}
