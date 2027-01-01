// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// What a RouterOS test needs from the lab's router besides the workflow host: a NetTiller client of its own (a separate DI container, so the oracle never shares a session gate with the workers) that reads the router
/// back and sets up and restores the interfaces a test owns, with a session factory that retries a login the router refuses.
/// </summary>
/// <remarks>
/// <para>
/// The router throttles SSH logins (about twenty are accepted in a burst, then roughly one every ten seconds), so a test keeps the logins it makes itself low: it opens one session for a whole sequence of reads and
/// changes (<see cref="UseSessionAsync{T}"/>) instead of one login per read, and the flags of an interface are read from the terse listing itself, which is the router's own report and does not depend on the
/// PortDown profile that the workflow under test uses. The guest cannot be reached by <c>containerlab exec</c> (it is a virtual machine inside the container), so this client is also the only way to read it back.
/// </para>
/// <para>
/// <see cref="Logins"/> counts the logins this client made and the router refused; the host of the workflow counts its own (<see cref="NetTillerWorkerHost.Logins"/>).
/// </para>
/// </remarks>
internal sealed class MikroTikNode : IDisposable
{
	/// <summary>The command that lists one interface by name in the terse form; append the name.</summary>
	public const string INTERFACE_BY_NAME = "/interface print terse without-paging where name=";

	private static readonly ConfigOptions _send = new();

	private readonly ServiceProvider _provider;

	private MikroTikNode(DeployedContainerLab lab, NetTillerOptions options, ServiceProvider provider, RefusedLoginCounter logins)
	{
		Lab = lab;
		Options = options;
		_provider = provider;
		Logins = logins;
		Client = provider.GetRequiredService<INetTillerClient>();
		Target = new DeviceTarget(options.Host ?? throw new InvalidOperationException("The lab options of the RouterOS node have no host."), options.Port, options.DeviceType, MikroTikLab.NODE);
	}

	/// <summary>Gets the deployed lab.</summary>
	public DeployedContainerLab Lab { get; }

	/// <summary>Gets the options of the client.</summary>
	public NetTillerOptions Options { get; }

	/// <summary>Gets the client.</summary>
	public INetTillerClient Client { get; }

	/// <summary>Gets the target of the router.</summary>
	public DeviceTarget Target { get; }

	/// <summary>Gets the count of the logins this client made and the router refused.</summary>
	public RefusedLoginCounter Logins { get; }

	/// <summary>Creates a node handle with a client of its own.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="password">The password the preparation set.</param>
	/// <returns>The handle; dispose it when the test ends.</returns>
	public static MikroTikNode Create(DeployedContainerLab lab, string password)
	{
		ArgumentNullException.ThrowIfNull(lab);

		NetTillerOptions options = LabOptions(lab, password);
		RefusedLoginCounter logins = new();
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(copy => NetTillerWorkerHost.CopyOptions(options, copy)).UseSshProtocol(ssh => NetTillerWorkerHost.CopySshOptions(LabSshSettings.For(options), ssh))
			.AddRouterOsAlgorithms(options.DeviceType);
		_ = services.AddRefusedLoginRetry(logins);
		return new MikroTikNode(lab, options, services.BuildServiceProvider(), logins);
	}

	/// <summary>The connection options of every RouterOS client and worker domain of these tests (see <see cref="ClabLabs.MikroTikDeviceOptions(DeployedContainerLab, string, string)"/>).</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="password">The password the preparation set.</param>
	/// <returns>The options.</returns>
	public static NetTillerOptions LabOptions(DeployedContainerLab lab, string password) => ClabLabs.MikroTikDeviceOptions(lab, MikroTikLab.NODE, password);

	/// <summary>Describes the default credential domain of a worker host for this router: its options, and the retry of a login the router refuses.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="password">The password the preparation set.</param>
	/// <param name="configure">Adjusts the options of the domain.</param>
	/// <returns>The domain.</returns>
	public static NetTillerDomain Domain(DeployedContainerLab lab, string password, Action<NetTillerOptions>? configure = null)
	{
		NetTillerOptions options = LabOptions(lab, password);
		configure?.Invoke(options);
		return new NetTillerDomain(null, options) { RetriesRefusedLogins = true };
	}

	/// <summary>Gets the flags of an interface from a terse listing: <c>R</c> running, <c>X</c> disabled, empty for an enabled interface that does not run, <see langword="null"/> for an interface the router does not have.</summary>
	/// <param name="session">The session to read on.</param>
	/// <param name="name">The interface name.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The flags, without blanks, or <see langword="null"/>.</returns>
	public static async Task<string?> FlagsAsync(DeviceSession session, string name, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);

		CommandResult listing = await session.SendCommandAsync(INTERFACE_BY_NAME + name, null, cancellationToken).ConfigureAwait(false);
		return RouterOsListing.FlagsOf(listing.Output, name);
	}

	/// <summary>Reads the flags of an interface until they are the expected ones or the time is up.</summary>
	/// <param name="session">The session to read on.</param>
	/// <param name="name">The interface name.</param>
	/// <param name="expected">The flags waited for; <see langword="null"/> waits for the interface to be gone.</param>
	/// <param name="timeout">How long to read.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The first flags read that equal <paramref name="expected"/>, or the last flags read when the time ran out.</returns>
	public static async Task<string?> WaitForFlagsAsync(DeviceSession session, string name, string? expected, TimeSpan timeout, CancellationToken cancellationToken)
	{
		Stopwatch clock = Stopwatch.StartNew();
		string? flags = await FlagsAsync(session, name, cancellationToken).ConfigureAwait(false);
		while (!string.Equals(flags, expected, StringComparison.Ordinal) && clock.Elapsed < timeout)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken).ConfigureAwait(false);
			flags = await FlagsAsync(session, name, cancellationToken).ConfigureAwait(false);
		}

		return flags;
	}

	/// <summary>Runs an operation on one session of the router, so that a sequence of reads and changes costs one login.</summary>
	/// <typeparam name="T">The type of the result.</typeparam>
	/// <param name="operation">The operation.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>What the operation returned.</returns>
	public Task<T> UseSessionAsync<T>(Func<DeviceSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken) =>
		Client.ExecuteAsync(Target, operation, cancellationToken);

	/// <summary>Sends configuration lines on a session; a line the router rejects fails the test.</summary>
	/// <param name="session">The session.</param>
	/// <param name="lines">The lines, in order.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the router has taken every line.</returns>
	public static async Task SendAsync(DeviceSession session, IReadOnlyList<string> lines, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);

		_ = await session.SendConfigAsync(lines, _send, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Puts the router back: sends the lines that remove what a test created, best effort (a failure here must not hide the failure of the test that called it, so it is reported to the output only).</summary>
	/// <param name="lines">The lines that undo the test; each must succeed when its object is already gone (<c>remove [find name=...]</c>).</param>
	/// <returns>A task that completes when the attempt is over.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Restoring the lab runs in a finally block: whatever goes wrong there must not replace the failure of the test.")]
	public async Task RestoreAsync(params IReadOnlyList<string> lines)
	{
		try
		{
			using CancellationTokenSource limit = new(TimeSpan.FromMinutes(3));
			_ = await Client.SendConfigAsync(Target, lines, _send, limit.Token).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			TestContext.Current.SendDiagnosticMessage($"Restoring the RouterOS configuration ({string.Join("; ", lines)}) failed: {ex.GetType().Name}: {ex.Message}");
		}
	}

	/// <summary>Builds the line that removes a bridge and does not fail when it is gone.</summary>
	/// <param name="name">The bridge name.</param>
	/// <returns>The line.</returns>
	public static string RemoveBridge(string name) => $"/interface bridge remove [find name={name}]";

	/// <summary>Builds the line that removes a VLAN and does not fail when it is gone.</summary>
	/// <param name="name">The VLAN name.</param>
	/// <returns>The line.</returns>
	public static string RemoveVlan(string name) => $"/interface vlan remove [find name={name}]";

	/// <summary>Builds the line that removes an EoIP tunnel and does not fail when it is gone.</summary>
	/// <param name="name">The tunnel name.</param>
	/// <returns>The line.</returns>
	public static string RemoveTunnel(string name) => $"/interface eoip remove [find name={name}]";

	/// <summary>Builds the line that creates an EoIP tunnel whose peer does not answer: enabled, and never running.</summary>
	/// <param name="name">The tunnel name.</param>
	/// <param name="tunnelId">The tunnel id, unique among the tunnels of the lab.</param>
	/// <returns>The line.</returns>
	public static string AddTunnel(string name, int tunnelId) => string.Create(CultureInfo.InvariantCulture, $"/interface eoip add name={name} remote-address=10.99.99.1 tunnel-id={tunnelId}");

	/// <inheritdoc/>
	public void Dispose() => _provider.Dispose();
}
