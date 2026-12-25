// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>
/// A <see cref="ServerHost"/> that logs anyone in with <see cref="ServerHost.PASSWORD"/> and has no handler but those
/// a test adds.
/// </summary>
internal static class HandlerHost
{
	/// <summary>Makes and starts the host.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the start.</param>
	/// <param name="handlers">The shell and command handler, or <see langword="null"/> for none.</param>
	/// <param name="allows">What the policy allows; everything when it is <see langword="null"/>.</param>
	/// <param name="configure">Further set-up.</param>
	public static async Task<ServerHost> StartAsync(
		CancellationToken cancellationToken,
		SessionHandlers? handlers = null,
		Func<SshAuthorizationRequest, bool>? allows = null,
		Action<ISshServerBuilder>? configure = null)
	{
		ServerHost host = new(
			builder =>
			{
				builder.UsePasswordVerifier(ServerHost.OWNER, new ServerHost.AnyUserPassword());
				builder.AddAuthorizationPolicy(ServerHost.OWNER, "test", new SelectivePolicy(allows ?? (static _ => true)));

				if (handlers is not null)
				{
					builder.UseShellHandler(ServerHost.OWNER, handlers).UseCommandHandler(ServerHost.OWNER, handlers);
				}

				configure?.Invoke(builder);
			},
			withDefaults: false,
			withCommands: false);
		await host.StartServicesAsync(cancellationToken);

		return host;
	}
}
