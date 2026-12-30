// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Tests of the SSH channel seam: the capability flags, the options, and a provider that follows the contract.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshChannelProviderTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies the defaults of the capabilities: a carrier that says nothing can run commands and nothing else, and leaves no room beside the shell.
	/// </summary>
	[Fact]
	public void Capabilities_Defaults_SupportOnlyExecAndOneChannel()
	{
		// Arrange
		SshChannelCapabilities capabilities = new();

		// Assert
		Assert.True(capabilities.Supports(SshChannelKind.Exec));
		Assert.False(capabilities.Supports(SshChannelKind.DirectTcpIp));
		Assert.False(capabilities.Supports((SshChannelKind)9));
		Assert.Equal(1, capabilities.MaxConcurrentChannels);
	}

	/// <summary>
	/// Verifies the defaults and the validation of the channel options, which bound every channel in time and in memory.
	/// </summary>
	[Fact]
	public void Options_Defaults_AreBoundedAndValidationReportsEveryProblem()
	{
		// Arrange
		SshChannelOptions defaults = new();
		SshChannelOptions broken = new() { OpenTimeout = TimeSpan.Zero, MaxBufferedBytes = 0 };

		// Act
		IReadOnlyList<string> problems = broken.Validate();

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(30), defaults.OpenTimeout);
		Assert.Equal(16 * 1024 * 1024, defaults.MaxBufferedBytes);
		Assert.Empty(defaults.Validate());
		Assert.Equal(2, problems.Count);
		Assert.Contains(problems, static problem => problem.StartsWith("OpenTimeout:", StringComparison.Ordinal));
		Assert.Contains(problems, static problem => problem.StartsWith("MaxBufferedBytes:", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the kinds of channel are exec and a forwarded TCP connection, with the values they always had, so that no kind of the contract is one that a provider can never open.
	/// </summary>
	[Fact]
	public void ChannelKinds_AreExecAndDirectTcpIp_WithTheirNumbersUnchanged()
	{
		// Act
		SshChannelKind[] kinds = Enum.GetValues<SshChannelKind>();

		// Assert
		Assert.Equal([SshChannelKind.Exec, SshChannelKind.DirectTcpIp], kinds);
		Assert.Equal([0, 2], [.. kinds.Select(static kind => (int)kind)]);
	}

	/// <summary>
	/// Verifies that the provider contract opens the two kinds of channel and the capabilities state the same two, so that no member of the contract is one that always refuses.
	/// </summary>
	[Fact]
	public void Contract_OpensExecAndDirectTcpIpOnly_AndTheCapabilitiesStateTheSame()
	{
		// Act
		string[] methods = [.. typeof(ISshChannelProvider).GetMethods().Where(static method => !method.IsSpecialName).Select(static method => method.Name).Order(StringComparer.Ordinal)];
		string[] flags = [.. typeof(SshChannelCapabilities).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly).Where(static property => property.PropertyType == typeof(bool)).Select(static property => property.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["OpenDirectTcpIpAsync", "OpenExecAsync"], methods);
		Assert.Equal(["SupportsDirectTcpIp", "SupportsExec"], flags);
	}

	/// <summary>
	/// Verifies that a carrier that cannot forward a connection says so with an unsupported failure and opens nothing.
	/// </summary>
	[Fact]
	public async Task OpenDirectTcpIp_WhenTheCarrierCannot_ThrowsUnsupported()
	{
		// Arrange
		FakeSshChannelProvider provider = new(new SshChannelCapabilities { SupportsExec = true, SupportsDirectTcpIp = false, MaxConcurrentChannels = 4 });

		// Act
		DeviceUnsupportedException exception = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await provider.OpenDirectTcpIpAsync("10.0.0.1", 830, cancellationToken: Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.Unsupported, exception.FailureKind);
		Assert.False(exception.IsRetriable);
	}

	/// <summary>
	/// Verifies the channel budget: the shell counts, an open beyond the budget fails at once with a retriable busy failure, and a closed channel frees its slot.
	/// </summary>
	[Fact]
	public async Task Open_BeyondTheBudget_FailsFastWithBusyAndAClosedChannelFreesItsSlot()
	{
		// Arrange
		FakeSshChannelProvider provider = new(new SshChannelCapabilities { MaxConcurrentChannels = 2 });

		// Act
		ISshChannel first = await provider.OpenExecAsync("scp -t /tmp/a", cancellationToken: Ct);
		DeviceBusyException busy = await Assert.ThrowsAsync<DeviceBusyException>(async () => await provider.OpenExecAsync("scp -t /tmp/b", cancellationToken: Ct));
		await first.DisposeAsync();
		await using ISshChannel second = await provider.OpenExecAsync("scp -t /tmp/b", cancellationToken: Ct);

		// Assert
		Assert.True(busy.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, busy.DeviceStateImpact);
		Assert.Equal(["scp -t /tmp/a", "scp -t /tmp/b", "scp -t /tmp/b"], provider.Commands);
	}

	/// <summary>
	/// Verifies that an open observes cancellation.
	/// </summary>
	[Fact]
	public async Task Open_WithACancelledToken_Throws()
	{
		// Arrange
		FakeSshChannelProvider provider = new(new SshChannelCapabilities { SupportsDirectTcpIp = true, MaxConcurrentChannels = 3 });
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act / Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await provider.OpenDirectTcpIpAsync("10.0.0.1", 830, cancellationToken: cancelled.Token));
	}

	/// <summary>
	/// Verifies the shape of a channel: an exec channel has an error stream and an exit status that is known at the end, other kinds have neither, and the writing direction can be completed.
	/// </summary>
	[Fact]
	public async Task Channel_HasStreamsAnExitStatusAndCompletesWriting()
	{
		// Arrange
		FakeSshChannelProvider provider = new(new SshChannelCapabilities { SupportsDirectTcpIp = true, MaxConcurrentChannels = 5 });
		await using ISshChannel exec = await provider.OpenExecAsync("cat", cancellationToken: Ct);
		await using ISshChannel forwarded = await provider.OpenDirectTcpIpAsync("10.0.0.1", 830, cancellationToken: Ct);

		// Act
		await exec.CompleteWritingAsync(Ct);
		SshChannelExit execExit = await exec.WaitForExitAsync(Ct);
		SshChannelExit forwardedExit = await forwarded.WaitForExitAsync(Ct);

		// Assert
		Assert.Equal(SshChannelKind.Exec, exec.Kind);
		Assert.NotNull(exec.ErrorStream);
		Assert.True(((FakeSshChannel)exec).WritingCompleted);
		Assert.Equal(7, execExit.ExitStatus);
		Assert.Null(execExit.ExitSignal);
		Assert.Equal(SshChannelKind.DirectTcpIp, forwarded.Kind);
		Assert.Null(forwarded.ErrorStream);
		Assert.Null(forwardedExit.ExitStatus);
	}

	/// <summary>
	/// Verifies that the contract names no type of an SSH library: the seam is implementable without a reference to one.
	/// </summary>
	[Fact]
	public void Contract_NamesNoSshLibraryType()
	{
		// Arrange
		Type[] types = [typeof(ISshChannelProvider), typeof(ISshChannel), typeof(SshChannelCapabilities), typeof(SshChannelOptions), typeof(SshChannelExit), typeof(SshChannelKind)];

		// Act
		string[] offending =
		[
			.. types
				.SelectMany(static type => type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
				.SelectMany(static member => ReferencedTypes(member))
				.Where(static type => type.Namespace?.StartsWith("GoldBull.Ssh", StringComparison.Ordinal) == true)
				.Select(static type => type.FullName ?? type.Name),
		];

		// Assert
		Assert.Empty(offending);
	}

	private static IEnumerable<Type> ReferencedTypes(MemberInfo member) => member switch
	{
		MethodInfo method => method.GetParameters().Select(static parameter => parameter.ParameterType).Append(method.ReturnType),
		PropertyInfo property => [property.PropertyType],
		_ => [],
	};
}
