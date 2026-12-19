// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the operation transcript is experimental; NetTiller.Core implements it

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// Opens the transcripts of the leases of one credential domain.
/// </summary>
/// <param name="sink">The sink of the domain, which may join several.</param>
/// <param name="secretsOf">The masker of the secrets of the domain and of the credentials of one call.</param>
/// <param name="closeTimeout">The close timeout of the options of the domain.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed class OperationTranscripts(ISessionTranscriptSink sink, Func<DeviceCredentials, SecretMasker> secretsOf, TimeSpan closeTimeout, TimeProvider timeProvider, ILogger logger)
{
	/// <summary>Opens the transcript of a lease.</summary>
	/// <param name="lease">The lease, whose identifier the transcript takes.</param>
	/// <param name="credentials">The credentials of the call, decoded.</param>
	/// <param name="descriptor">The protocol.</param>
	/// <param name="redactor">The redactor of the payloads of the protocol.</param>
	/// <param name="cancellationToken">A token to cancel the open.</param>
	/// <returns>The transcript.</returns>
	/// <exception cref="NetTillerException">The sink could not open the transcript; the message is fixed.</exception>
	internal async ValueTask<OperationTranscript> OpenAsync(
		DeviceEndpointLease lease, DeviceCredentials credentials, DeviceEndpointDescriptor descriptor, IPayloadRedactor redactor, CancellationToken cancellationToken)
	{
		SecretMasker secrets = secretsOf(credentials);
		SessionTranscriptRecorder recorder = await SessionTranscriptRecorder.OpenAsync(
			sink,
			new TranscriptSessionInfo { SessionId = lease.SessionId, DeviceType = lease.Endpoint.DeviceType, Kind = TranscriptKind.Rpc },
			secrets.Secrets,
			timeProvider,
			logger,
			recordWrites: true,
			closeTimeout,
			cancellationToken).ConfigureAwait(false);

		return new OperationTranscript(
			recorder,
			redactor,
			secrets,
			lease.Endpoint.Protocol,
			!descriptor.PayloadRedaction,
			SessionTranscriptRecorder.LimitOf(closeTimeout),
			timeProvider,
			logger);
	}
}
