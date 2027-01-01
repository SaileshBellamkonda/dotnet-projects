// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.NetTiller.Protocol.Snmp.Codec;
using GoldBull.NetTiller.Protocol.Snmp.Loopback;
using GoldBull.NetTiller.Protocol.Snmp.Transport;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Tests of a session end to end against the loopback engine, over UDP and on manual clocks: requests at each level, synchronization, refusals and replies that are not to be trusted.</summary>
public sealed class UsmSessionTests : IAsyncDisposable
{
	private const string DESCRIPTION = "1.3.6.1.2.1.1.1.0";

	private const string CONTACT = "1.3.6.1.2.1.1.4.0";

	// The secrets of the session and of the agent. All of them, the wrong one too, end the same way, so that one search finds any of them.
	private const string AUTH_PASSWORD = "maplesyrup";

	private const string PRIV_PASSWORD = "newsyrup";

	private const string SECRET_MARK = "syrup";

	private static readonly TimeSpan _attempt = TimeSpan.FromSeconds(5);

	// Real time, only so that a broken session fails the test instead of hanging it.
	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(10);

	private readonly ManualTimeProvider _time = new();

	// The clock of the agent, apart from that of the session so that the two can disagree.
	private readonly ManualTimeProvider _engineTime = new();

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
		variables.Add(CONTACT, MiniBer.OctetString("nobody"u8));
		_engine = new SnmpV3Agent(variables, _engineTime);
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

	[Theory]
	[InlineData("None", "None", 2)]
	[InlineData("Sha1", "None", 3)]
	[InlineData("Sha1", "Aes128", 3)]
	[InlineData("Sha256", "Aes128", 3)]
	[InlineData("Sha512", "Aes128", 3)]
	public async Task TheFirstRequest_DiscoversAndSynchronizes_AndTheNextOneDoesNot(string auth, string priv, int first)
	{
		using UsmSession session = Session(Enum.Parse<SnmpAuthProtocol>(auth), Enum.Parse<SnmpPrivProtocol>(priv));

		Assert.Equal("agent", await Description(session, TestContext.Current.CancellationToken));
		Assert.Equal(first, _agent.Datagrams.Count);
		Advance(TimeSpan.FromSeconds(1000));
		Assert.Equal("agent", await Description(session, TestContext.Current.CancellationToken));
		Assert.Equal(first + 1, _agent.Datagrams.Count);
	}

	[Fact]
	public async Task APrivateSet_IsStored_AndNeitherItsValueNorASecretIsSentInTheClear()
	{
		using UsmSession session = Session();
		List<byte[]> replies = [];
		_alter = reply =>
		{
			replies.Add(reply!); // the engine answers every request of this test
			return reply;
		};

		Assert.Equal("operations", await Value(session, Set(CONTACT, "operations"), TestContext.Current.CancellationToken));
		Assert.Equal("operations", await Value(session, Get(CONTACT), TestContext.Current.CancellationToken));

		Assert.All(_agent.Datagrams.Concat(replies), static datagram =>
		{
			Assert.Equal(-1, datagram.AsSpan().IndexOf("operations"u8));
			Assert.Equal(-1, datagram.AsSpan().IndexOf("syrup"u8));
		});
	}

	[Fact]
	public async Task AnAgentWhoseClockIsAhead_IsSynchronizedWithOnce()
	{
		using UsmSession session = Session();
		_ = await Description(session, TestContext.Current.CancellationToken);

		_engineTime.Advance(TimeSpan.FromSeconds(1000));

		Assert.Equal("agent", await Description(session, TestContext.Current.CancellationToken));
		Assert.Equal(5, _agent.Datagrams.Count);
		_ = await Description(session, TestContext.Current.CancellationToken);
		Assert.Equal(6, _agent.Datagrams.Count);
	}

	[Fact]
	public async Task ARebootedAgent_IsSynchronizedWithOnce()
	{
		using UsmSession session = Session();
		_ = await Description(session, TestContext.Current.CancellationToken);

		_engine.Reboot();

		Assert.Equal("agent", await Description(session, TestContext.Current.CancellationToken));
		Assert.Equal(5, _agent.Datagrams.Count);
	}

	[Fact]
	public async Task ASecondTimeRefusal_FailsTheRequest()
	{
		using UsmSession session = Session();
		_ = await Description(session, TestContext.Current.CancellationToken);
		_before = () => _engine.RejectNext(AgentReport.NotInTimeWindow);

		_ = await Failure<DeviceAuthenticationException>(session, SnmpUsmFailure.NotInTimeWindow, TestContext.Current.CancellationToken);

		Assert.Equal(5, _agent.Datagrams.Count);
	}

	// Two datagrams are discovery and synchronization: the request is not sent, and nothing is sent again.
	[Theory]
	[InlineData(AUTH_PASSWORD, "nobody", "UnknownUserName")]
	[InlineData("wrongsyrup", "tester", "WrongDigest")]
	public async Task AWrongPasswordOrUser_FailsAsARefusalOfTheCredentials_WithoutARetry(string password, string name, string failure)
	{
		using UsmSession session = Session(password: password, name: name);

		DeviceAuthenticationException refusal = await Failure<DeviceAuthenticationException>(
			session, Enum.Parse<SnmpUsmFailure>(failure), TestContext.Current.CancellationToken);

		Assert.True(refusal.IsDeviceRefusal);
		Assert.Equal(2, _agent.Datagrams.Count);
	}

	[Fact]
	public async Task ALevelTheUserDoesNotHave_FailsAsUnsupported()
	{
		using UsmSession session = Session();
		_engine.AddUser("tester", AgentAuthProtocol.Sha1, AUTH_PASSWORD);

		DeviceAuthenticationException refusal = await Failure<DeviceAuthenticationException>(
			session, SnmpUsmFailure.UnsupportedSecurityLevel, TestContext.Current.CancellationToken);

		Assert.False(refusal.IsDeviceRefusal);
		Assert.Equal(3, _agent.Datagrams.Count);
	}

	[Theory]
	[InlineData("DecryptionError", "DecryptionError", typeof(DeviceAuthenticationException))]
	[InlineData("UnknownCounter", "UnknownReport", typeof(DeviceProtocolException))]
	public async Task AReportToTheRequest_IsClassified(string report, string failure, Type type)
	{
		using UsmSession session = Session();
		_ = await Description(session, TestContext.Current.CancellationToken);
		_before = () => _engine.RejectNext(Enum.Parse<AgentReport>(report));

		NetTillerException refusal = await Assert.ThrowsAnyAsync<NetTillerException>(() => Description(session, TestContext.Current.CancellationToken));

		Assert.IsType(type, refusal);
		Assert.Equal(Enum.Parse<SnmpUsmFailure>(failure), refusal.UsmFailure());
		Assert.Equal(4, _agent.Datagrams.Count);
	}

	[Fact]
	public async Task AnUnknownEngineReport_AfterDiscovery_FailsOnce_AndTheNextRequestDiscoversAgain()
	{
		using UsmSession session = Session();
		_ = await Description(session, TestContext.Current.CancellationToken);
		_engine.RejectNext(AgentReport.UnknownEngineId);

		_ = await Failure<DeviceProtocolException>(session, SnmpUsmFailure.UnknownEngineId, TestContext.Current.CancellationToken);

		Assert.Equal("agent", await Description(session, TestContext.Current.CancellationToken));
		Assert.Equal(6, _agent.Datagrams.Count);
	}

	[Fact]
	public async Task ADiscoveryAnswer_WithAnEngineIdentifierThatIsTooShort_Fails()
	{
		using UsmSession session = Session();
		_alter = static reply => (AgentV3Message.Read(reply!) with { EngineId = [1, 2, 3, 4] }).Encode(); // discovery is answered

		_ = await Failure<DeviceProtocolException>(session, SnmpUsmFailure.InvalidDiscovery, TestContext.Current.CancellationToken);

		Assert.Single(_agent.Datagrams);
	}

	[Fact]
	public async Task BootsAtTheirMaximum_LockTheSession()
	{
		using UsmSession session = Session();
		_ = await Description(session, TestContext.Current.CancellationToken);
		_engine.Boots = int.MaxValue;

		_ = await Failure<DeviceAuthenticationException>(session, SnmpUsmFailure.EngineBootsExhausted, TestContext.Current.CancellationToken);
		_ = await Failure<DeviceAuthenticationException>(session, SnmpUsmFailure.EngineBootsExhausted, TestContext.Current.CancellationToken);

		Assert.Equal(4, _agent.Datagrams.Count);
	}

	// A changed reply and one without its code are dropped, so that the request is sent again.
	[Theory]
	[InlineData(false, "None")]
	[InlineData(false, "Aes128")]
	[InlineData(true, "None")]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The task is awaited before the session is disposed.")]
	public async Task AReply_ThatCannotBeTrusted_IsDropped(bool stripped, string priv)
	{
		using UsmSession session = Session(priv: Enum.Parse<SnmpPrivProtocol>(priv));
		_ = await Description(session, TestContext.Current.CancellationToken);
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

		Task<string> description = Description(session, TestContext.Current.CancellationToken);
		await LetTheAttemptRunOut(4, TestContext.Current.CancellationToken);

		Assert.Equal("agent", await description);
		Assert.Equal(5, _agent.Datagrams.Count);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The task is awaited before the session is disposed.")]
	public async Task AnOldReply_SentAgain_IsDropped()
	{
		using UsmSession session = Session();
		byte[]? old = null;
		_alter = reply =>
		{
			old = reply;
			return reply;
		};
		_ = await Description(session, TestContext.Current.CancellationToken);
		bool isReplayed = false;
		_alter = reply =>
		{
			if (isReplayed)
			{
				return reply;
			}

			isReplayed = true;
			return old;
		};

		Task<string> description = Description(session, TestContext.Current.CancellationToken);
		await LetTheAttemptRunOut(4, TestContext.Current.CancellationToken);

		Assert.Equal("agent", await description);
		Assert.Equal(5, _agent.Datagrams.Count);
	}

	// The reply carries the message identifier that is waited for, the time of an earlier reply and a code that is right for both, so only the time window can refuse it. Inside the window it is accepted.
	[Theory]
	[InlineData(100, false)]
	[InlineData(1000, true)]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The task is awaited before the session is disposed.")]
	public async Task ASignedReply_WithAnOldTime_IsDroppedOnceThatTimeHasLeftTheWindow(int seconds, bool isDropped)
	{
		using UsmSession session = Session(priv: SnmpPrivProtocol.None);
		byte[]? old = null;
		_alter = reply =>
		{
			old = reply;
			return reply;
		};
		_ = await Description(session, TestContext.Current.CancellationToken);
		Advance(TimeSpan.FromSeconds(seconds));
		bool isBackdated = false;
		_alter = reply =>
		{
			if (isBackdated)
			{
				return reply;
			}

			isBackdated = true;
			return WithTimeOf(reply!, old!); // both requests were answered
		};

		Task<string> description = Description(session, TestContext.Current.CancellationToken);
		if (isDropped)
		{
			await LetTheAttemptRunOut(4, TestContext.Current.CancellationToken);
		}

		Assert.Equal("agent", await description);
		Assert.Equal(isDropped ? 5 : 4, _agent.Datagrams.Count);
	}

	[Fact]
	public async Task TheSmallerMessageSizeOfTheAgent_BoundsLaterRequests()
	{
		using UsmSession session = Session();
		SnmpPdu large = Set(CONTACT, new string('x', 600));
		_ = await Value(session, large, TestContext.Current.CancellationToken);
		_engine.MaxMessageSize = 484;
		_ = await Description(session, TestContext.Current.CancellationToken);
		int sent = _agent.Datagrams.Count;

		_ = await Assert.ThrowsAsync<ArgumentException>(() => Value(session, large, TestContext.Current.CancellationToken));

		Assert.Equal(sent, _agent.Datagrams.Count);
		Assert.Equal("agent", await Description(session, TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task ALegacyProtocol_ThatIsOff_SendsNothing()
	{
		using UsmSession session = Session(SnmpAuthProtocol.Md5, SnmpPrivProtocol.None);

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Description(session, TestContext.Current.CancellationToken));

		Assert.Empty(_agent.Datagrams);
	}

	private static SnmpPdu Get(string oid) => new(SnmpPduType.GetRequest, 0, 0, 0, [new SnmpVarBind(new SnmpOid(oid), SnmpValue.Null)]);

	private static SnmpPdu Set(string oid, string value) =>
		new(SnmpPduType.SetRequest, 0, 0, 0, [new SnmpVarBind(new SnmpOid(oid), SnmpValue.OctetString(Encoding.UTF8.GetBytes(value)))]);

	// The text of the one variable of the response.
	private static async Task<string> Value(UsmSession session, SnmpPdu request, CancellationToken cancellationToken = default)
	{
		SnmpPdu response = await session.SendAsync(request, 2, cancellationToken).WaitAsync(_limit, cancellationToken);
		return Assert.Single(response.VarBinds).Value!.Text; // a response binds a value
	}

	private static Task<string> Description(UsmSession session, CancellationToken cancellationToken = default) => Value(session, Get(DESCRIPTION), cancellationToken);

	// A failure of the security model, whose text holds no secret.
	private static async Task<TException> Failure<TException>(UsmSession session, SnmpUsmFailure expected, CancellationToken cancellationToken = default)
		where TException : NetTillerException
	{
		TException failure = await Assert.ThrowsAsync<TException>(() => Description(session, cancellationToken));
		Assert.Equal(expected, failure.UsmFailure());
		Assert.DoesNotContain(SECRET_MARK, failure.ToString(), StringComparison.Ordinal);
		return failure;
	}

	private UsmSession Session(
		SnmpAuthProtocol auth = SnmpAuthProtocol.Sha1, SnmpPrivProtocol priv = SnmpPrivProtocol.Aes128, string password = AUTH_PASSWORD, string name = "tester")
	{
		_engine.AddUser(
			"tester",
			Enum.Parse<AgentAuthProtocol>(auth.ToString()),
			AUTH_PASSWORD,
			Enum.Parse<AgentPrivProtocol>(priv.ToString()),
			PRIV_PASSWORD);
		UsmUser user = new(name, auth, Encoding.UTF8.GetBytes(password), priv, Encoding.UTF8.GetBytes(PRIV_PASSWORD));
		return new UsmSession(_exchange, user, new SnmpOptions(), new SnmpLimits(), _keys, UsmAlgorithmProvider.Instance, _time);
	}

	// Moves the clock of the session and that of the agent together.
	private void Advance(TimeSpan by)
	{
		_time.Advance(by);
		_engineTime.Advance(by);
	}

	// Waits until the agent has answered this many requests and then lets the session give up on the last one.
	private async Task LetTheAttemptRunOut(int handled, CancellationToken cancellationToken = default)
	{
		await _agent.WaitForHandledAsync(handled, cancellationToken).WaitAsync(_limit, cancellationToken);
		_time.Advance(_attempt);
	}

	// The reply with the engine time of an earlier one and the code made anew, which takes the key.
	private byte[] WithTimeOf(byte[] reply, byte[] earlier)
	{
		AgentV3Message changed = AgentV3Message.Read(reply);
		changed = changed with { Time = AgentV3Message.Read(earlier).Time, Mac = new byte[changed.Mac.Length] };
		byte[] key = AgentUsmCrypto.Localize(AgentAuthProtocol.Sha1, AUTH_PASSWORD, _engine.EngineId.Span);
		return (changed with { Mac = AgentUsmCrypto.Mac(AgentAuthProtocol.Sha1, key, changed.Encode()) }).Encode();
	}
}
