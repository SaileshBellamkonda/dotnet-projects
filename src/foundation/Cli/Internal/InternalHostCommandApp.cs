// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Cli.Internal;

/// <summary>
/// Internal <see cref="HostCommandApp"/> implementation produced by <see cref="HostCommandApplicationBuilder"/>.
/// </summary>
/// <remarks>
/// <para>
/// This class wires together the DI container built by the host builder, the CLI argument list, and
/// the Spectre.Console command configurator into a single <see cref="CommandApp"/> invocation inside
/// <see cref="RunAsync"/>. The commands are canceled by <see cref="ConsoleAppCancellationTokenSource"/> or by the caller's token.
/// </para>
/// </remarks>
internal sealed class InternalHostCommandApp : HostCommandApp
{
	/// <summary>The command-line arguments forwarded to the Spectre.Console command runner at execution time.</summary>
	private readonly IEnumerable<string> _args;

	/// <summary>The Spectre.Console type registrar backed by the host's DI container, used to build the <see cref="CommandApp"/>.</summary>
	private readonly ITypeRegistrar _registrar;

	/// <summary>The optional delegate that configures the Spectre.Console command tree; <see langword="null"/> when no commands are registered.</summary>
	private readonly Action<IConfigurator>? _commandConfigurator;

	/// <summary>
	/// Initializes a new <see cref="InternalHostCommandApp"/> from an <see cref="HostCommandApplicationBuilder"/>.
	/// </summary>
	/// <param name="hostApplicationBuilder">The application builder that provides the DI registrar, args, and command configurator.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="hostApplicationBuilder"/> is <see langword="null"/>.</exception>
	public InternalHostCommandApp(HostCommandApplicationBuilder hostApplicationBuilder)
	{
		ArgumentNullException.ThrowIfNull(hostApplicationBuilder);
		_args = hostApplicationBuilder.Args;
		_registrar = hostApplicationBuilder;
		_commandConfigurator = hostApplicationBuilder.ConfigureCommandConfigurator;
	}

	/// <inheritdoc/>
	public override async Task<int> RunAsync(CancellationToken cancellationToken = default)
	{
		using ConsoleAppCancellationTokenSource console = new();
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(console.Token, cancellationToken);
		CommandApp _app = new(_registrar);
		if (_commandConfigurator is not null)
		{
			_app.Configure(_commandConfigurator);
		}
		return await _app.RunAsync(_args, linked.Token).ConfigureAwait(false);
	}
}
