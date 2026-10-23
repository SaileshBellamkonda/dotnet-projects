// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the registration of command policies (<c>AddCommandPolicy</c> in its three forms): what each form registers, that a pattern which is refused is refused when the policy is added and nothing is kept, that the policies
/// are shared by every credential domain, and which of them are kept once by type.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommandPolicyRegistrationTests : IDisposable
{
	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	/// <summary>
	/// Verifies that a missing builder, callback or policy is refused by every form.
	/// </summary>
	[Fact]
	public void AddCommandPolicy_RefusesNullArguments()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => GovernanceBuilderExtensions.AddCommandPolicy(null!, static _ => { }));
		_ = Assert.Throws<ArgumentNullException>(() => builder.ConfigureGovernance(static governance => governance.AddCommandPolicy((Action<CommandPolicyOptions>)null!)));
		_ = Assert.Throws<ArgumentNullException>(static () => GovernanceBuilderExtensions.AddCommandPolicy<RecordingCommandPolicy>(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => GovernanceBuilderExtensions.AddCommandPolicy(null!, new RecordingCommandPolicy()));
		_ = Assert.Throws<ArgumentNullException>(() => builder.ConfigureGovernance(static governance => governance.AddCommandPolicy((ICommandPolicy)null!)));
	}

	/// <summary>
	/// Verifies that every form returns the builder, for chaining.
	/// </summary>
	[Fact]
	public void AddCommandPolicy_ReturnsTheBuilder()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act and Assert
		Assert.Same(builder, builder.ConfigureGovernance(static governance => governance.AddCommandPolicy(static o => o.DenyPatterns.Add("^reload"))));
		Assert.Same(builder, builder.ConfigureGovernance(static governance => governance.AddCommandPolicy<RecordingCommandPolicy>()));
		Assert.Same(builder, builder.ConfigureGovernance(static governance => governance.AddCommandPolicy(new SecondPolicy())));
	}

	/// <summary>
	/// Verifies that the callback runs at once, once, and that a policy over the patterns it set is registered as a singleton that denies what they deny.
	/// </summary>
	[Fact]
	public void AddCommandPolicy_WithACallback_RunsItAtOnce_AndRegistersAPolicyOverThePatterns()
	{
		// Arrange
		ServiceCollection services = new();
		int calls = 0;

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(governance => governance.AddCommandPolicy(o =>
		{
			calls++;
			o.DenyPatterns.Add("^reload");
		}));
		int callsAfterAdding = calls;
		ServiceProvider provider = Build(services);
		ICommandPolicy policy = Assert.Single(provider.GetServices<ICommandPolicy>());

		// Assert
		Assert.Equal(1, callsAfterAdding);
		Assert.Equal(1, calls);
		Assert.False(policy.Evaluate(PolicyContexts.For(DeviceOperationKind.SendCommand), ["reload"]).Allowed);
		Assert.True(policy.Evaluate(PolicyContexts.For(DeviceOperationKind.SendCommand), ["show version"]).Allowed);
		Assert.Same(policy, provider.GetServices<ICommandPolicy>().Single());
	}

	/// <summary>
	/// Verifies that a pattern which is refused is refused when the policy is added, with the fixed message and the name of the callback as the parameter, that the pattern is not in the message, and that nothing is registered.
	/// </summary>
	/// <param name="pattern">The pattern.</param>
	/// <param name="messageStart">The start of the fixed message.</param>
	[Theory]
	[InlineData("", "A command policy pattern is null, empty or white space.")]
	[InlineData("   ", "A command policy pattern is null, empty or white space.")]
	[InlineData("secret-token-4711(", "A command policy pattern is not a valid regular expression.")]
	[InlineData("(?=secret-token-4711)", "A command policy pattern uses a construct that the linear-time regular expression engine cannot run.")]
	[InlineData("(secret-token-4711)\\1", "A command policy pattern uses a construct that the linear-time regular expression engine cannot run.")]
	public void AddCommandPolicy_WithARefusedPattern_ThrowsAtOnce_AndRegistersNothing(string pattern, string messageStart)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		ArgumentException deny = Assert.Throws<ArgumentException>(() => builder.ConfigureGovernance(governance => governance.AddCommandPolicy(o => o.DenyPatterns.Add(pattern))));
		ArgumentException allow = Assert.Throws<ArgumentException>(() => builder.ConfigureGovernance(governance => governance.AddCommandPolicy(o => o.AllowPatterns.Add(pattern))));

		// Assert
		ArgumentException[] failures = [deny, allow];
		foreach (ArgumentException failure in failures)
		{
			Assert.StartsWith(messageStart, failure.Message, StringComparison.Ordinal);
			Assert.Equal("configure", failure.ParamName);
			Assert.DoesNotContain("secret-token-4711", failure.ToString(), StringComparison.Ordinal);
			Assert.Null(failure.InnerException);
		}

		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(ICommandPolicy));
	}

	/// <summary>
	/// Verifies that a pattern of more than 1024 characters is refused when the policy is added.
	/// </summary>
	[Fact]
	public void AddCommandPolicy_WithAPatternThatIsTooLong_ThrowsAtOnce()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => builder.ConfigureGovernance(static governance => governance.AddCommandPolicy(static o => o.DenyPatterns.Add(new string('a', 1025)))));

		// Assert
		Assert.StartsWith("A command policy pattern has more than 1024 characters.", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(ICommandPolicy));
	}

	/// <summary>
	/// Verifies that a policy with no pattern is accepted, and allows everything.
	/// </summary>
	[Fact]
	public void AddCommandPolicy_WithNoPatterns_IsAccepted()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddCommandPolicy(static _ => { }));
		ICommandPolicy policy = Assert.Single(Build(services).GetServices<ICommandPolicy>());

		// Assert
		Assert.True(policy.Evaluate(PolicyContexts.For(DeviceOperationKind.SendCommand), ["reload"]).Allowed);
	}

	/// <summary>
	/// Verifies that the callback form adds one policy for each call and does not keep them once by type: two calls with different patterns give two policies, and both apply, in registration order, with a command allowed only
	/// when every policy allows it.
	/// </summary>
	[Fact]
	public void AddCommandPolicy_WithTwoCallbacks_AddsTwoPolicies_AndBothApply()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddCommandPolicy(static o => o.DenyPatterns.Add("^reload")).AddCommandPolicy(static o => o.DenyPatterns.Add("^write erase")));
		ServiceProvider provider = Build(services);
		ICommandPolicy[] policies = [.. provider.GetServices<ICommandPolicy>()];

		// Act
		DeviceUnsupportedException first = Assert.IsType<DeviceUnsupportedException>(CommandPolicyEnforcer.Check(policies, PolicyContexts.OperationFor(DeviceOperationKind.SendCommand), "reload"));
		DeviceUnsupportedException second = Assert.IsType<DeviceUnsupportedException>(CommandPolicyEnforcer.Check(policies, PolicyContexts.OperationFor(DeviceOperationKind.SendCommand), "write erase"));
		DeviceUnsupportedException? allowed = CommandPolicyEnforcer.Check(policies, PolicyContexts.OperationFor(DeviceOperationKind.SendCommand), "show version");

		// Assert
		Assert.Null(allowed);
		Assert.Equal(2, policies.Length);
		Assert.Contains("policy.denied", first.Message, StringComparison.Ordinal);
		Assert.Contains("policy.denied", second.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a policy is shared by every credential domain: one added through a keyed builder is registered without a key, so the default domain finds it, and the policies come in registration order for every form.
	/// </summary>
	[Fact]
	public void AddCommandPolicy_RegistersForEveryDomain_InOrder()
	{
		// Arrange
		ServiceCollection services = new();
		SecondPolicy second = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: "lab").ConfigureGovernance(static governance => governance.AddCommandPolicy<RecordingCommandPolicy>());
		_ = services.AddNetTiller().ConfigureGovernance(governance => governance.AddCommandPolicy(second));
		ServiceProvider provider = Build(services);

		// Assert
		ICommandPolicy[] policies = [.. provider.GetServices<ICommandPolicy>()];
		Assert.IsType<RecordingCommandPolicy>(policies[0]);
		Assert.Same(second, policies[1]);
		Assert.Empty(provider.GetKeyedServices<ICommandPolicy>("lab"));
	}

	/// <summary>
	/// Verifies that a policy added by type or as an instance is kept once by type, however often and through whichever builder and form it is added, so that a plugin which is configured once for each credential domain adds it once.
	/// </summary>
	[Fact]
	public void AddCommandPolicy_ByTypeOrInstance_KeepsOnePolicyOfEachType()
	{
		// Arrange
		ServiceCollection services = new();
		SecondPolicy second = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddCommandPolicy<RecordingCommandPolicy>().AddCommandPolicy<RecordingCommandPolicy>().AddCommandPolicy(new RecordingCommandPolicy()));
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureGovernance(governance => governance.AddCommandPolicy<RecordingCommandPolicy>().AddCommandPolicy(second).AddCommandPolicy(second).AddCommandPolicy(new SecondPolicy()).AddCommandPolicy<SecondPolicy>());
		ServiceProvider provider = Build(services);

		// Assert
		ICommandPolicy[] policies = [.. provider.GetServices<ICommandPolicy>()];
		Assert.Equal(2, policies.Length);
		Assert.IsType<RecordingCommandPolicy>(policies[0]);
		Assert.Same(second, policies[1]);
	}

	/// <summary>
	/// Verifies that a registration whose type cannot be told (a factory) does not keep a policy of that type from being added.
	/// </summary>
	[Fact]
	public void AddCommandPolicy_AfterAFactoryRegistration_StillRegistersThePolicy()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<ICommandPolicy>(static _ => new RecordingCommandPolicy());

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddCommandPolicy<RecordingCommandPolicy>());
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal(2, provider.GetServices<ICommandPolicy>().Count());
	}

	/// <summary>
	/// Verifies that a policy added by type is a singleton, and that registering policies adds no operation filter: the policy is checked by the client before the pipeline.
	/// </summary>
	[Fact]
	public void AddCommandPolicy_Generic_RegistersASingleton_AndNoFilter()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddCommandPolicy<RecordingCommandPolicy>());
		ServiceProvider provider = Build(services);

		// Act and Assert
		Assert.Same(provider.GetServices<ICommandPolicy>().Single(), provider.GetServices<ICommandPolicy>().Single());
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(INetTillerOperationFilter));
	}

	private sealed class SecondPolicy : RecordingCommandPolicy;
}
