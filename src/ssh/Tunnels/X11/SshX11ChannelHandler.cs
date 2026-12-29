// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Accounts;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>
/// Answers an <c>x11</c> channel: on a client that asked for forwarding it carries the program to the display, everywhere
/// else it refuses.
/// </summary>
/// <remarks>
/// <para>
/// The display is connected only once the program has shown the substitute cookie, and is given its own cookie in that
/// place. The cookie arrives as data of the channel, so the open is confirmed first: a program that does not show it, and
/// one whose display cannot be reached, has its channel closed.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 6.3.1 and 6.3.2.
/// </para>
/// </remarks>
internal sealed class SshX11ChannelHandler(
	IOptionsMonitor<SshLimits> limits,
	string limitsName,
	TimeProvider time,
	ILogger? logger) : ISshChannelHandler, ISshUserScoped
{
	// How long a program may stay silent once the display has closed its side.
	private static readonly TimeSpan Linger = TimeSpan.FromSeconds(5);

	public string ChannelType => SshX11Names.CHANNEL;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The using statement disposes what was admitted.")]
	public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
	{
		if (request.Connection.IsServer
			|| SshX11ClientForwarding.Find(request.Connection) is not { } forwarding
			|| forwarding.Admit() is not { } admission)
		{
			throw new SshChannelOpenException("X11 forwarding was not asked for.")
			{
				FailureReason = SshChannelOpenFailureReason.AdministrativelyProhibited,
			};
		}

		using (admission)
		{
			TimeSpan limit = limits.Get(limitsName).ForwardingConnectTimeout;
			ISshChannel channel = await request
				.AcceptAsync(new SshChannelOptions { IsForwarding = true }, cancellationToken)
				.ConfigureAwait(false);

			await using (channel.ConfigureAwait(false))
			{
				SshX11Setup? setup = await VerifyAsync(forwarding, channel, limit, cancellationToken).ConfigureAwait(false);

				// The room taken for this channel is given back once it is known whose it is, not when its traffic ends.
				admission.Dispose();

				if (setup is null)
				{
					SshX11Log.ProgramRefused(logger);

					return;
				}

				await CarryAsync(admission.Display, setup, channel, limit, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	// Returns the setup of a program that showed the cookie of a session, and null for every other.
	private async Task<SshX11Setup?> VerifyAsync(
		SshX11ClientForwarding forwarding,
		ISshChannel channel,
		TimeSpan limit,
		CancellationToken cancellationToken)
	{
		SshX11Setup? setup;

		// A program that says nothing keeps a channel, so it has this long to speak.
		using (CancellationTokenSource late = new(limit, time))
		using (CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, late.Token))
		{
			try
			{
				setup = await SshX11Setup.ReadAsync(channel.Stream, either.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (late.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
			{
				return null;
			}
		}

		if (setup is null || forwarding.TryServe(setup.ProtocolName, setup.ProtocolData))
		{
			return setup;
		}

		setup.Clear();

		return null;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever stops the display from being reached closes the channel.")]
	private async Task CarryAsync(
		ISshX11Display real,
		SshX11Setup setup,
		ISshChannel channel,
		TimeSpan limit,
		CancellationToken cancellationToken)
	{
		ISshDuplex display;

		using (Activity? span = SshX11Telemetry.StartForward())
		{
			try
			{
				using CancellationTokenSource late = new(limit, time);
				using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, late.Token);
				display = await real.ConnectAsync(either.Token).ConfigureAwait(false);
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				setup.Clear();
				SshX11Telemetry.CountAttempt(SshX11Telemetry.TARGET, span, exception);
				SshX11Log.DisplayNotReached(logger, SshX11Telemetry.ErrorType(exception));

				return;
			}

			SshX11Telemetry.CountAttempt(SshX11Telemetry.TARGET, span, failure: null);
		}

		await using (display.ConfigureAwait(false))
		{
			byte[] sent = setup.WithCookie(real.Cookie.Span);

			try
			{
				await display.Stream.WriteAsync(sent, cancellationToken).ConfigureAwait(false);
				await display.Stream.FlushAsync(cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				CryptographicOperations.ZeroMemory(sent);
				setup.Clear();
			}

			SshX11Log.ProgramConnected(logger);
			SshX11Telemetry.CountOpen(SshX11Telemetry.TARGET, 1);

			try
			{
				await SshDuplexRelay.RelayAsync(channel, display, Linger, time, cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				SshX11Telemetry.CountOpen(SshX11Telemetry.TARGET, -1);
			}
		}
	}
}
