// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// The fixture of the Core-only live tier: a NetTiller client and session factory built the way a consumer builds them (<c>AddNetTiller</c>), pointed at one real SSH server with its host key pinned.
/// </summary>
/// <remarks>
/// It holds no container and no lab. The server comes from <see cref="SshTargetFixture"/>; a test that needs a router lab builds the <see cref="LiveNode"/> itself and takes the factory from here.
/// A client made by one of the <c>CreateRecording</c> methods records the transport of every session it opens.
/// </remarks>
internal sealed class LiveClient : IDisposable
{
	/// <summary>The name of the environment variable that switches the recording of live sessions on: its value is the directory that receives the fixtures. It is not set by default, so CI and the plain Docker tier write no file.</summary>
	public const string RECORD_VARIABLE = "NETTILLER_IT_RECORD";

	// The folder of the session log directory that receives the recordings (the recording decorator writes there).
	private const string RECORDINGS_FOLDER = "recordings";

	private readonly ServiceProvider _provider;
	private readonly string? _recordingDirectory;

	private LiveClient(ServiceProvider provider, LiveNode node, string? recordingDirectory = null)
	{
		_provider = provider;
		_recordingDirectory = recordingDirectory;
		Node = node;
		Client = provider.GetRequiredService<INetTillerClient>();
		Factory = provider.GetRequiredService<IDeviceSessionFactory>();
	}

	/// <summary>Gets the node the client is pointed at.</summary>
	public LiveNode Node { get; }

	/// <summary>Gets the client under test.</summary>
	public INetTillerClient Client { get; }

	/// <summary>Gets the session factory under test (the one the client itself uses).</summary>
	public IDeviceSessionFactory Factory { get; }

	/// <summary>Gets the directory that the record switch names.</summary>
	/// <value>The full path of the value of <see cref="RECORD_VARIABLE"/>, or <see langword="null"/> when the variable is not set or is blank: recording is off.</value>
	public static string? RecordDirectory => RecordDirectoryOf(Environment.GetEnvironmentVariable(RECORD_VARIABLE));

	/// <summary>Reads the value of the record switch.</summary>
	/// <param name="value">The value of <see cref="RECORD_VARIABLE"/>, or <see langword="null"/> when the variable is not set.</param>
	/// <returns>The full path of the trimmed value, or <see langword="null"/> when the value is <see langword="null"/>, empty or white space: recording is off.</returns>
	public static string? RecordDirectoryOf(string? value) => string.IsNullOrWhiteSpace(value) ? null : Path.GetFullPath(value.Trim());

	/// <summary>Gets the files of the recordings that the sessions of this client have written so far: one file for each session that was opened.</summary>
	/// <value>The full paths of the files, in name order; empty for a client that does not record.</value>
	public IReadOnlyList<string> RecordedFiles =>
		_recordingDirectory is not null && Directory.Exists(Path.Combine(_recordingDirectory, RECORDINGS_FOLDER))
			? [.. Directory.GetFiles(Path.Combine(_recordingDirectory, RECORDINGS_FOLDER), "*.ndjson").Order(StringComparer.Ordinal)]
			: [];

	/// <summary>Creates a live client for an SSH server.</summary>
	/// <param name="target">The server.</param>
	/// <param name="withSecret">Whether the client carries the sudo secret of the target (a Linux session then has a configuration mode).</param>
	/// <returns>The live client; dispose it when the test ends.</returns>
	public static LiveClient Create(SshTarget target, bool withSecret = false)
	{
		ArgumentNullException.ThrowIfNull(target);

		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(options =>
		{
			target.Apply(options);
			if (withSecret)
			{
				options.PrivilegedModeSecret = target.Secret;
			}
		}).UseSshProtocol(target.ApplySsh);

		return new LiveClient(services.BuildServiceProvider(), LiveNode.FromTarget(target, withSecret));
	}

	/// <summary>Creates a live client for a node that does not come from an SSH target (a lab router): only the session factory is meaningful.</summary>
	/// <param name="node">The node.</param>
	/// <returns>The live client; dispose it when the test ends.</returns>
	public static LiveClient Create(LiveNode node)
	{
		ArgumentNullException.ThrowIfNull(node);

		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(options =>
		{
			options.Username = node.Connection.Username;
			options.Password = node.Connection.Password;
			options.DeviceType = node.DeviceType;
		}).UseSshProtocol(static ssh => ssh.HostKeyVerification = SshHostKeyVerificationMode.AcceptAny).AddRouterOsAlgorithms(node.DeviceType);

		return new LiveClient(services.BuildServiceProvider(), node);
	}

	/// <summary>Creates a live client for an SSH server whose sessions are recorded: the transport of every session is written, with the secrets of the login masked, to the <c>recordings</c> folder of a directory.</summary>
	/// <param name="target">The server.</param>
	/// <param name="directory">The directory for the session logs and the recordings: an absolute path that the caller owns (a fresh temporary directory).</param>
	/// <param name="configureBuilder">Further changes to the builder of the client (the template engine, for example), or <see langword="null"/>.</param>
	/// <returns>The live client; dispose it when the test ends.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="directory"/> is empty or white space.</exception>
	public static LiveClient CreateRecording(SshTarget target, string directory, Action<INetTillerBuilder>? configureBuilder = null)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);

		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(options =>
		{
			target.Apply(options);
			options.SessionLogDirectory = directory;
		}).UseSshProtocol(target.ApplySsh).ConfigureDecorators(static decorators => decorators.AddRecording());
		configureBuilder?.Invoke(builder);

		return new LiveClient(services.BuildServiceProvider(), LiveNode.FromTarget(target), directory);
	}

	/// <summary>
	/// Creates a live client for a lab router whose sessions are recorded: the transport of every session is written, with the secrets of the login masked, to the <c>recordings</c> folder of a directory. The client takes the timeouts of the node, as the router clients of the live tier do.
	/// </summary>
	/// <param name="node">The node.</param>
	/// <param name="directory">The directory for the session logs and the recordings: an absolute path that the caller owns (a fresh temporary directory).</param>
	/// <param name="retryRefusedLogins">Whether a login that the router refuses is tried again for a while (a router that throttles logins after a burst).</param>
	/// <param name="configureBuilder">Further changes to the builder of the client (the template engine, for example), or <see langword="null"/>.</param>
	/// <returns>The live client; dispose it when the test ends.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="directory"/> is empty or white space.</exception>
	public static LiveClient CreateRecording(LiveNode node, string directory, bool retryRefusedLogins = false, Action<INetTillerBuilder>? configureBuilder = null)
	{
		ArgumentNullException.ThrowIfNull(node);
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);

		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(options =>
		{
			options.Username = node.Connection.Username;
			options.Password = node.Connection.Password;
			options.DeviceType = node.DeviceType;
			options.ConnectionTimeout = node.Connection.ConnectionTimeout;
			options.ReadTimeout = node.Connection.ReadTimeout;
			options.SessionCloseTimeout = node.Connection.SessionCloseTimeout;
			options.SessionLogDirectory = directory;
		}).UseSshProtocol(static ssh => ssh.HostKeyVerification = SshHostKeyVerificationMode.AcceptAny).ConfigureDecorators(static decorators => decorators.AddRecording())
			.AddRouterOsAlgorithms(node.DeviceType);
		configureBuilder?.Invoke(builder);
		if (retryRefusedLogins)
		{
			_ = services.AddRefusedLoginRetry();
		}

		return new LiveClient(services.BuildServiceProvider(), node, directory);
	}

	/// <inheritdoc/>
	public void Dispose() => _provider.Dispose();
}
