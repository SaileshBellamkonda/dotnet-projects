// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>Something that succeeds or fails once, with its span and its measurement.</summary>
/// <remarks>
/// <para>
/// The first outcome counts; one that is disposed without any has failed.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshServerOperation(Activity? span, Action<string?> record) : IDisposable
{
	/// <summary>The error type where nothing more is known.</summary>
	public const string REFUSED = "refused";

	private int _ended;

	public void Succeed() => End(errorType: null, reason: null);

	public void Fail(Exception failure) => End(SshServerTelemetry.ErrorType(failure), (failure as SshException)?.DisconnectReason);

	public void Refuse(SshDisconnectReason? reason = null) => End(REFUSED, reason);

	public void Dispose() => Refuse();

	private void End(string? errorType, SshDisconnectReason? reason)
	{
		if (Interlocked.Exchange(ref _ended, 1) != 0)
		{
			return;
		}

		if (errorType is not null)
		{
			SshServerTelemetry.Fail(span, errorType, reason);
		}

		record(errorType);
		span?.Dispose();
	}
}
