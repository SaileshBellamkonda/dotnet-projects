// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Server.Middleware;

namespace GoldBull.Ssh.ThirdPartyExtension;

/// <summary>
/// Refuses a command line that holds a control character, such as a line break, which would let one request hold several
/// commands of a shell.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SampleCommandMiddleware : ISshServerMiddleware<SshCommandMiddlewareContext>
{
	/// <inheritdoc/>
	public async ValueTask InvokeAsync(
		SshCommandMiddlewareContext context,
		SshMiddlewareNext<SshCommandMiddlewareContext> next,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(next);

		// Returning without calling next refuses the command.
		if (context.Command.Any(char.IsControl))
		{
			return;
		}

		await next(context, cancellationToken).ConfigureAwait(false);
	}
}
