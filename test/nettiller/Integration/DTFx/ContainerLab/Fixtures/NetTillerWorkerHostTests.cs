// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connections;

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// Hermetic tests of <see cref="NetTillerWorkerHost"/>: the option copy that replaced the field-by-field one, the domain rules, and the host mechanics (test-only orchestrations, history, external events, the secrecy
/// scan) over its real in-process Durable Task server and worker. No Docker and no device are involved: the orchestrations here are test-only ones that touch no device.
/// </summary>
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerWorkerHostTests
{
	private const string PARENT_NAME = "nt-clab-it-test/Parent";

	private const string CHILD_NAME = "nt-clab-it-test/Child";

	private const string LEAKY_NAME = "nt-clab-it-test/Leaky";

	private const string VERSION = "1.0";

	private const string LEAKED_SECRET = "Leaked-S3cret-value";

	/// <summary>
	/// Verifies that the copy takes the device type, the private key and the session limit.
	/// </summary>
	[Fact]
	public void CopyOptions_CopiesThePropertiesTheFieldByFieldCopyDropped()
	{
		// Arrange
		NetTillerOptions source = new()
		{
			Host = "127.0.0.1",
			Port = 2222,
			DeviceType = "linux",
			Username = "nt",
			Password = "pw",
			PrivateKey = "key-material",
			MaxConcurrentSessionsPerDevice = 3,
		};
		NetTillerOptions target = new();

		// Act
		NetTillerWorkerHost.CopyOptions(source, target);

		// Assert
		Assert.Equal("linux", target.DeviceType);
		Assert.Equal("key-material", target.PrivateKey);
		Assert.Equal(3, target.MaxConcurrentSessionsPerDevice);
	}

	/// <summary>
	/// Verifies that EVERY public property of the options is copied, so a property added to <see cref="NetTillerOptions"/> later cannot be dropped silently the way three were: each one is set to a value that differs from its default,
	/// copied, and compared (and a property of a type this test cannot fill fails the test until it is taught). The test reads the properties by reflection, which the copy itself no longer does.
	/// </summary>
	[Fact]
	public void CopyOptions_CopiesEveryPublicProperty()
	{
		// Arrange
		NetTillerOptions source = new();
		FillWithNonDefaultValues(source);
		NetTillerOptions target = new();

		// Act
		NetTillerWorkerHost.CopyOptions(source, target);

		// Assert
		AssertEveryPropertyEqual(source, target);
	}

	/// <summary>
	/// Verifies that EVERY public property of the SSH options is copied, the pins, the jump host (a deep copy of every one of its properties) and the connection-info hook included, so a property added to
	/// <see cref="SshOptions"/> or <see cref="SshJumpHostOptions"/> later cannot be dropped silently.
	/// </summary>
	[Fact]
	public void CopySshOptions_CopiesEveryPublicProperty()
	{
		// Arrange
		SshOptions source = new();
		FillWithNonDefaultValues(source);
		SshOptions target = new();

		// Act
		NetTillerWorkerHost.CopySshOptions(source, target);

		// Assert
		AssertEveryPropertyEqual(source, target);
		Assert.NotSame(source.JumpHost, target.JumpHost);
	}

	/// <summary>
	/// Verifies that the copy owns its collections: changing the source afterwards does not change what the worker was given.
	/// </summary>
	[Fact]
	public void CopyOptions_DeepCopiesTheCollections()
	{
		// Arrange
		NetTillerOptions source = new();
		source.SecretLinePatterns.Add("^secret");
		NetTillerOptions target = new();
		NetTillerWorkerHost.CopyOptions(source, target);

		// Act
		source.SecretLinePatterns.Add("^more");

		// Assert
		Assert.Equal(["^secret"], target.SecretLinePatterns);
	}

	/// <summary>
	/// Verifies that a copy replaces what the target already held (the defaults the options callback starts from).
	/// </summary>
	[Fact]
	public void CopyOptions_ReplacesWhatTheTargetHeld()
	{
		// Arrange
		NetTillerOptions source = new();
		NetTillerOptions target = new();
		target.SecretLinePatterns.Add("^old");

		// Act
		NetTillerWorkerHost.CopyOptions(source, target);

		// Assert
		Assert.Empty(target.SecretLinePatterns);
	}

	/// <summary>
	/// Verifies that the SSH options are copied with their host key policy and pins, that the jump host is a deep copy, and that a copy replaces the pins the target already held.
	/// </summary>
	[Fact]
	public void CopySshOptions_CopiesThePinsAndDeepCopiesTheJumpHost()
	{
		// Arrange
		SshOptions source = new()
		{
			HostKeyVerification = SshHostKeyVerificationMode.AcceptAny,
			KeepAliveInterval = TimeSpan.FromSeconds(3),
			JumpHost = new SshJumpHostOptions { Host = "bastion", Port = 2200, Username = "jump", Password = "jump-pw" },
		};
		source.HostKeyFingerprints["127.0.0.1:2222"] = "SHA256:abc";
		SshOptions target = new();
		target.HostKeyFingerprints["old:1"] = "SHA256:old";

		// Act
		NetTillerWorkerHost.CopySshOptions(source, target);
		source.JumpHost.Host = "other";
		source.HostKeyFingerprints["127.0.0.1:2222"] = "SHA256:changed";

		// Assert
		Assert.Equal(SshHostKeyVerificationMode.AcceptAny, target.HostKeyVerification);
		Assert.Equal(TimeSpan.FromSeconds(3), target.KeepAliveInterval);
		Assert.Equal(["127.0.0.1:2222"], target.HostKeyFingerprints.Keys);
		Assert.Equal("SHA256:abc", target.HostKeyFingerprints["127.0.0.1:2222"]);
		Assert.NotSame(source.JumpHost, target.JumpHost);
		Assert.Equal("bastion", target.JumpHost!.Host);
		Assert.Equal(2200, target.JumpHost.Port);
		Assert.Equal("jump", target.JumpHost.Username);
		Assert.Equal("jump-pw", target.JumpHost.Password);
	}

	/// <summary>
	/// Verifies that a host is refused without a domain, with two domains of the same key, with two default domains, and with a keyed domain that asks to retry refused logins (the retry wraps the unkeyed session factory, which would give
	/// that domain the transports and SSH settings of the default one).
	/// </summary>
	[Fact]
	public async Task StartAsync_WithInvalidDomains_Throws()
	{
		// Arrange
		NetTillerOptions options = new();

		// Act / Assert
		_ = await Assert.ThrowsAsync<ArgumentException>(() => NetTillerWorkerHost.StartAsync([], cancellationToken: TestContext.Current.CancellationToken));
		_ = await Assert.ThrowsAsync<ArgumentException>(() => NetTillerWorkerHost.StartAsync([new NetTillerDomain("a", options), new NetTillerDomain("a", options)], cancellationToken: TestContext.Current.CancellationToken));
		_ = await Assert.ThrowsAsync<ArgumentException>(() => NetTillerWorkerHost.StartAsync([NetTillerDomain.Default(options), NetTillerDomain.Default(options)], cancellationToken: TestContext.Current.CancellationToken));
		_ = await Assert.ThrowsAsync<ArgumentException>(() => NetTillerWorkerHost.StartAsync([new NetTillerDomain("a", options) { RetriesRefusedLogins = true }], cancellationToken: TestContext.Current.CancellationToken));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => NetTillerWorkerHost.StartAsync((NetTillerOptions)null!, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Verifies which secrets a domain is scanned for: its password, enable secret and key passphrase and the jump host's password and passphrase by default; exactly the explicit list when one is given (an empty list opts out, as a lab with a
	/// fixed well-known password such as VyOS's <c>admin</c> must).
	/// </summary>
	[Fact]
	public void Secrets_AreDerivedFromTheOptionsUnlessListedExplicitly()
	{
		// Arrange
		NetTillerOptions options = new()
		{
			Password = "pw-1",
			PrivilegedModeSecret = "enable-2",
			PrivateKeyPassphrase = "phrase-3",
		};
		LabSshSettings.For(options).JumpHost = new SshJumpHostOptions { Password = "jump-4", PrivateKeyPassphrase = "jump-phrase-5" };

		// Act
		NetTillerDomain derived = NetTillerDomain.Default(options);
		NetTillerDomain optedOut = derived with { ScannedSecrets = [] };
		NetTillerDomain explicitList = derived with { ScannedSecrets = ["only-this"] };
		NetTillerDomain bare = NetTillerDomain.Default(new NetTillerOptions());

		// Assert
		Assert.Equal(["pw-1", "enable-2", "phrase-3", "jump-4", "jump-phrase-5"], derived.Secrets);
		Assert.Empty(optedOut.Secrets);
		Assert.Equal(["only-this"], explicitList.Secrets);
		Assert.Empty(bare.Secrets);
	}

	/// <summary>
	/// Verifies the host mechanics end to end over its real server and worker, with no device: a test-only parent orchestration (registered through <c>extraOrchestrations</c>) waits for an external event, schedules a test-only child, and
	/// completes; the test watches the history and the child's completion, raises the event, and gets the result, with several credential domains registered.
	/// </summary>
	[Fact]
	public async Task StartOrchestrationAsync_WithATestOnlyParent_RunsItsChildAndHonoursAnExternalEvent()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NetTillerDomain[] domains = [NetTillerDomain.Default(new NetTillerOptions { Password = "pw-default" }), new NetTillerDomain("other", new NetTillerOptions { Password = "pw-other" })];
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(domains, [typeof(ParentOrchestration), typeof(ChildOrchestration)], linuxRunningConfigCommand: "cat /etc/app.conf", cancellationToken);

		// Act
		OrchestrationInstance instance = await host.StartOrchestrationAsync(PARENT_NAME, VERSION, new ProbeInput());
		ClabHistory beforeEvent = await host.WaitForHistoryAsync(
			instance.InstanceId,
			static history => history.Events.Count > 0 && history.ChildInstanceIds.Count == 0,
			TimeSpan.FromSeconds(30),
			"the parent to start and wait for its event",
			cancellationToken);
		OrchestrationState? waiting = await host.GetStateAsync(instance.InstanceId);
		await host.RaiseEventAsync(instance.InstanceId, "go", "payload");
		IReadOnlyList<(OrchestrationState State, ClabHistory History)> tree = await host.WaitForTreeAsync(
			instance.InstanceId,
			static tree => tree.Count == 2 && tree[0].History.ChildrenFinished(CHILD_NAME) == 1,
			TimeSpan.FromSeconds(30),
			"the child orchestration to complete",
			cancellationToken);
		(OrchestrationState state, ProbeResult? result) = await host.WaitAsync<ProbeResult>(instance, TimeSpan.FromSeconds(30), cancellationToken);

		// Assert
		Assert.Empty(beforeEvent.ChildInstanceIds);
		Assert.NotEqual(OrchestrationStatus.Completed, waiting!.OrchestrationStatus);
		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.Equal("child saw payload", result!.Text);
		Assert.Equal(2, tree.Count);
		Assert.Equal(instance.InstanceId, tree[0].State.OrchestrationInstance.InstanceId);
		Assert.Equal([instance.InstanceId], host.InstanceIds);
		Assert.Contains("pw-default", host.Secrets);
		Assert.Contains("pw-other", host.Secrets);
		Assert.Contains(ClabSecretScan.PRIVATE_KEY_MARKER, host.Secrets);
	}

	/// <summary>
	/// Verifies the secrecy scan: an orchestration whose output holds a credential of any domain fails the wait, with a message that names where and not what.
	/// </summary>
	[Fact]
	public async Task WaitAsync_WhenTheOutputHoldsACredentialOfAnyDomain_FailsTheTest()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NetTillerDomain[] domains = [NetTillerDomain.Default(new NetTillerOptions { Password = "pw-default" }), new NetTillerDomain("other", new NetTillerOptions { Password = LEAKED_SECRET })];
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(domains, [typeof(LeakyOrchestration)], linuxRunningConfigCommand: null, cancellationToken);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => host.RunAsync<ProbeInput, ProbeResult>(LEAKY_NAME, VERSION, new ProbeInput(), cancellationToken));

		// Assert
		Assert.NotNull(failure);
		Assert.Contains("configured secret", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(LEAKED_SECRET, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a poll gives up at its deadline with a message that names what was waited for, and that cancellation of the caller is not mistaken for the deadline.
	/// </summary>
	[Fact]
	public async Task PollAsync_AtTheDeadline_ThrowsATimeoutThatNamesWhatWasWaitedFor()
	{
		// Arrange / Act
		TimeoutException timeout = await Assert.ThrowsAsync<TimeoutException>(
			() => NetTillerWorkerHost.PollAsync(() => Task.FromResult(1), static value => value > 1, TimeSpan.FromMilliseconds(300), "the value to exceed one", TestContext.Current.CancellationToken));
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => NetTillerWorkerHost.PollAsync(() => Task.FromResult(1), static value => value > 1, TimeSpan.FromSeconds(30), "never", cancelled.Token));

		// Assert
		Assert.Contains("the value to exceed one", timeout.Message, StringComparison.Ordinal);
	}

	private static void FillWithNonDefaultValues<T>(T options)
		where T : class
	{
		int index = 0;
		foreach (PropertyInfo property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
		{
			index++;
			if (property.GetIndexParameters().Length > 0)
			{
				continue;
			}

			if (!property.CanWrite)
			{
				switch (property.GetValue(options))
				{
					case List<string> patterns:
						patterns.Add($"^pattern{index}");
						break;
					case Dictionary<string, string> pins:
						pins[$"host{index}:22"] = $"pin{index}";
						break;
					default:
						Assert.Fail($"{typeof(T).Name}.{property.Name} is get-only of type {property.PropertyType}; teach this test (and NetTillerWorkerHost) about it.");
						break;
				}

				continue;
			}

			object current = property.GetValue(options)!;
			property.SetValue(options, SampleValue(typeof(T), property, current, index));
		}
	}

	private static object? SampleValue(Type owner, PropertyInfo property, object? current, int index)
	{
		Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
		if (type == typeof(string))
		{
			return $"{property.Name}-{index}";
		}

		if (type == typeof(int))
		{
			return 1000 + index;
		}

		if (type == typeof(bool))
		{
			return !(current is true);
		}

		if (type == typeof(TimeSpan))
		{
			return TimeSpan.FromSeconds(100 + index);
		}

		if (type.IsEnum)
		{
			return Enum.GetValues(type).Cast<object>().First(value => !Equals(value, current));
		}

		if (type == typeof(SshJumpHostOptions))
		{
			SshJumpHostOptions jumpHost = new();
			FillWithNonDefaultValues(jumpHost);
			return jumpHost;
		}

		if (type == typeof(Func<SshConnectionIdentity, SshConnectionIdentity>))
		{
			return new Func<SshConnectionIdentity, SshConnectionIdentity>(static identity => identity);
		}

		Assert.Fail($"{owner.Name}.{property.Name} has the type {property.PropertyType}, which this test cannot fill; teach it (and NetTillerWorkerHost) about it.");
		return null;
	}

	private static void AssertEveryPropertyEqual<T>(T expected, T actual)
		where T : class
	{
		foreach (PropertyInfo property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
		{
			object? expectedValue = property.GetValue(expected);
			object? actualValue = property.GetValue(actual);
			switch (expectedValue)
			{
				case List<string> expectedPatterns:
					Assert.NotEmpty(expectedPatterns);
					Assert.Equal(expectedPatterns, (List<string>)actualValue!);
					break;
				case Dictionary<string, string> expectedPins:
					Assert.NotEmpty(expectedPins);
					Assert.Equal(expectedPins, (Dictionary<string, string>)actualValue!);
					break;
				case SshJumpHostOptions expectedJumpHost:
					AssertEveryPropertyEqual(expectedJumpHost, (SshJumpHostOptions)actualValue!);
					break;
				default:
					Assert.True(Equals(expectedValue, actualValue), $"{typeof(T).Name}.{property.Name} was not copied: expected {expectedValue}, got {actualValue}.");
					break;
			}
		}
	}

	private sealed record ProbeInput : BaseInput;

	private sealed record ChildInput(string Payload) : BaseInput;

	private sealed record ProbeResult(string Text) : BaseResult;

	/// <summary>
	/// A test-only parent: waits for the external event <c>go</c>, schedules the child by name with its payload, and returns what the child returned. A test-only orchestration receives external events by overriding
	/// <c>OnEvent</c> (<c>OrchestrationBase</c> hands them to it) and awaiting a task completion source: the <c>WaitForEventAsync</c> extension of the Durable Task worker library listens on a context event that
	/// <c>OrchestrationBase</c> never raises, so using it here leaves the orchestration waiting forever (found by running it).
	/// </summary>
	[Orchestration(Name = PARENT_NAME, Version = VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
	private sealed class ParentOrchestration : OrchestrationBase<ProbeInput, ProbeResult>
	{
		private readonly TaskCompletionSource<string> _go = new();

		public override void OnEvent(OrchestrationContext context, string name, string input)
		{
			if (name == "go")
			{
				_ = _go.TrySetResult(input);
			}
		}

		protected override async Task<ProbeResult> ExecuteAsync(EOrchestrationContext context, ProbeInput input)
		{
			string payload = await _go.Task.ConfigureAwait(true);
			return await context.CreateSubOrchestrationInstance<ProbeResult>(CHILD_NAME, VERSION, $"{context.BaseContext.OrchestrationInstance.InstanceId}_child", new ChildInput(payload)).ConfigureAwait(true);
		}
	}

	/// <summary>A test-only child: returns the payload its parent handed it.</summary>
	[Orchestration(Name = CHILD_NAME, Version = VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
	private sealed class ChildOrchestration : OrchestrationBase<ChildInput, ProbeResult>
	{
		protected override Task<ProbeResult> ExecuteAsync(EOrchestrationContext context, ChildInput input) =>
			Task.FromResult(new ProbeResult($"child saw {input.Payload}"));
	}

	/// <summary>A test-only orchestration whose result carries a configured credential, to prove the secrecy scan catches it.</summary>
	[Orchestration(Name = LEAKY_NAME, Version = VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
	private sealed class LeakyOrchestration : OrchestrationBase<ProbeInput, ProbeResult>
	{
		protected override Task<ProbeResult> ExecuteAsync(EOrchestrationContext context, ProbeInput input) => Task.FromResult(new ProbeResult("the password is " + LEAKED_SECRET));
	}
}
