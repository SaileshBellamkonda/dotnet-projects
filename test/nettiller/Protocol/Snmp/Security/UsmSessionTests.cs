// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Snmp.Codec;
using GoldBull.NetTiller.Protocol.Snmp.Loopback;
using GoldBull.NetTiller.Protocol.Snmp.Transport;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Tests of discovery, synchronization and the refusals of a session against the loopback engine, on a manual clock.</summary>
public sealed class UsmSessionTests : IAsyncDisposable
{
	private const string DESCRIPTION = "1.3.6.1.2.1.1.1.0";

	private static readonly TimeSpan _attempt = TimeSpan.FromSeconds(5);

	// Real time, only so that a broken session fails the test instead of hanging it.
	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(10);

	private readonly ManualTimeProvider _time = new();

	private readonly UsmKeyCache _keys = new();

	private readonly SnmpV3Agent _engine;

	private readonly LoopbackSnmpAgent _agent;

	private readonly UdpSnmpExchange _exchange;

	// What the agent's answer goes through before it leaves.
	private Func<byte[]?, byte[]?> _alter = static reply => reply;

	private Action _before = static () => { };

	public UsmSessionTests()
	{
		SnmpAgentTable variables = new();
		variables.Add(DESCRIPTION, MiniBer.OctetString("agent"u8));
		_engine = new SnmpV3Agent(variables, _time);
		_agent = new LoopbackSnmpAgent(
			datagram =>
			{
				_before();
				return _alter(_engine.Answer(datagram));
			},
			_time);
		_exchange = new UdpSnmpExchange(_agent.EndPoint, _attempt, new SnmpLimits(), _time, TestContext.Current.CancellationToken);
	}

	public async ValueTask DisposeAsync()
	{
		await _exchange.DisposeAsync();
		await _agent.DisposeAsync();
		_keys.Dispose();
	}

	private UsmSession Session(
		SnmpAuthProtocol auth = SnmpAuthProtocol.Sha1, SnmpPrivProtocol priv = SnmpPrivProtocol.Aes128, string password = "maplesyrup", string name = "tester")
	{
		_engine.AddUser(
			"tester",
			Enum.Parse<AgentAuthProtocol>(auth.ToString()),
			"maplesyrup",
			Enum.Parse<AgentPrivProtocol>(priv.ToString()),
			"newsyrup");
		UsmUser user = new(name, auth, System.Text.Encoding.UTF8.GetBytes(password), priv, "newsyrup"u8.ToArray());
		return new UsmSession(_exchange, user, new SnmpOptions(), new SnmpLimits(), _keys, UsmAlgorithmProvider.Instance, _time);
	}

	private static Task<SnmpPdu> Send(UsmSession session) => session.SendAsync(
		new SnmpPdu(SnmpPduType.GetRequest, 0, 0, 0, [new SnmpVarBind(new SnmpOid(DESCRIPTION), SnmpValue.Null)]), 2, TestContext.Current.CancellationToken);

	private static async Task<string> Description(UsmSession session)
	{
		SnmpPdu response = await Send(session).WaitAsync(_limit, TestContext.Current.CancellationToken);
		return Assert.Single(response.VarBinds).Value!.Text;
	}

	[Theory]
	[InlineData("None", "None", 2)]
	[InlineData("Sha1", "None", 3)]
	[InlineData("Sha256", "Aes128", 3)]
	[InlineData("Sha512", "Aes128", 3)]
	public async Task TheFirstRequest_DiscoversAndSynchronizes_AndTheNextOneDoesNot(string auth, string priv, int first)
	{
		using UsmSession session = Session(Enum.Parse<SnmpAuthProtocol>(auth), Enum.Parse<SnmpPrivProtocol>(priv));

		Assert.Equal("agent", await Description(session));
		Assert.Equal(first, _agent.Datagrams.Count);
		_time.Advance(TimeSpan.FromSeconds(1000));
		Assert.Equal("agent", await Description(session));
		Assert.Equal(first + 1, _agent.Datagrams.Count);
	}

	[Fact]
	public async Task ARebootedAgent_IsSynchronizedWithOnce()
	{
		using UsmSession session = Session();
		_ = await Description(session);

		_engine.Reboot();

		Assert.Equal("agent", await Description(session));
		Assert.Equal(5, _agent.Datagrams.Count);
	}

	[Fact]
	public async Task ASecondTimeRefusal_FailsTheRequest()
	{
		using UsmSession session = Session();
		_ = await Description(session);
		_before = () => _engine.RejectNext(AgentReport.NotInTimeWindow);

		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => Description(session));

		Assert.Equal(5, _agent.Datagrams.Count);
	}

	[Theory]
	[InlineData("maplesyrup", "nobody")]
	[InlineData("wrongsyrup", "tester")]
	public async Task AWrongPasswordOrUser_FailsAsAuthentication(string password, string name)
	{
		using UsmSession session = Session(password: password, name: name);

		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => Description(session));
	}

	[Fact]
	public async Task AnUnknownEngineReport_AfterDiscovery_FailsOnce_AndTheNextRequestDiscoversAgain()
	{
		using UsmSession session = Session();
		_ = await Description(session);
		_engine.RejectNext(AgentReport.UnknownEngineId);

		_ = await Assert.ThrowsAsync<DeviceProtocolException>(() => Description(session));

		Assert.Equal("agent", await Description(session));
		Assert.Equal(6, _agent.Datagrams.Count);
	}

	[Fact]
	public async Task BootsAtTheirMaximum_LockTheSession()
	{
		using UsmSession session = Session();
		_ = await Description(session);
		_engine.Boots = int.MaxValue;

		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => Description(session));
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => Description(session));

		Assert.Equal(4, _agent.Datagrams.Count);
	}

	// A changed reply and one without its code are dropped, so that the request is sent again.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The task is awaited before the session is disposed.")]
	public async Task AReply_ThatCannotBeTrusted_IsDropped(bool stripped)
	{
		using UsmSession session = Session(priv: SnmpPrivProtocol.None);
		_ = await Description(session);
		bool isAltered = false;
		_alter = reply =>
		{
			if (isAltered)
			{
				return reply;
			}

			isAltered = true;
			if (!stripped)
			{
				reply![^1] ^= 1;
				return reply;
			}

			SnmpV3Message genuine = SnmpV3Message.Decode(reply, new SnmpLimits());
			return new SnmpV3Message
			{
				MessageId = genuine.MessageId,
				MaxSize = genuine.MaxSize,
				Security = genuine.Security with { AuthParameters = default },
				ScopedPdu = genuine.ScopedPdu,
			}.Encode(new SnmpLimits(), out _);
		};

		Task<string> description = Description(session);
		await _agent.WaitForHandledAsync(4, TestContext.Current.CancellationToken).WaitAsync(_limit, TestContext.Current.CancellationToken);
		_time.Advance(_attempt);

		Assert.Equal("agent", await description);
		Assert.Equal(5, _agent.Datagrams.Count);
	}

	[Fact]
	public async Task ALegacyProtocol_ThatIsOff_SendsNothing()
	{
		using UsmSession session = Session(SnmpAuthProtocol.Md5, SnmpPrivProtocol.None);

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Description(session));

		Assert.Empty(_agent.Datagrams);
	}
}
