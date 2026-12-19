// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The filter that records the span, the metrics and the health of every operation of the client.
/// </summary>
/// <remarks>
/// <para>
/// The client puts it in front of all other filters, so it times what a refusing or retrying filter does too, and it cannot be left out. It wraps the operation in a
/// <see cref="NetTillerOperationScope"/> of the operation that the kind maps to (a probe is a connect, everything else an operation of its own) and reports the outcome: success when the rest of the
/// pipeline returns, failure when it throws, with the exception handed to the scope, which records only its bounded type through <see cref="DeviceExceptionSanitizer"/> and never its message. The scope
/// is told the device type, the transport, the endpoint and the credential domain, and for a typed operation its name, access and endpoint session, and nothing else; no command, output or credential is available to this class.
/// </para>
/// </remarks>
internal sealed class TelemetryOperationFilter : INetTillerOperationFilter
{
	private readonly NetTillerTelemetry _telemetry;

	private readonly ILogger? _logger;

	private readonly IFailureClassifier? _classifier;

	/// <summary>Initializes a new instance of the <see cref="TelemetryOperationFilter"/> class.</summary>
	/// <param name="telemetry">The telemetry the scopes record into.</param>
	/// <param name="logger">The logger of the Debug lines of the scopes, or <see langword="null"/> for none.</param>
	/// <param name="classifier">The classifiers of failures of the container, which give the error type of a failure that is not an exception of NetTiller, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="telemetry"/> is <see langword="null"/>.</exception>
	internal TelemetryOperationFilter(NetTillerTelemetry telemetry, ILogger? logger = null, IFailureClassifier? classifier = null)
	{
		ArgumentNullException.ThrowIfNull(telemetry);

		_telemetry = telemetry;
		_logger = logger;
		_classifier = classifier;
	}

	/// <summary>Maps the kind of an operation of the client to the operation of the telemetry.</summary>
	/// <param name="kind">The kind.</param>
	/// <returns>The telemetry operation.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not defined.</exception>
	internal static NetTillerOperation OperationFor(DeviceOperationKind kind) => kind switch
	{
		DeviceOperationKind.TestConnection or DeviceOperationKind.Open => NetTillerOperation.Connect,
		DeviceOperationKind.SendCommand or DeviceOperationKind.SendCommands or DeviceOperationKind.Execute => NetTillerOperation.Command,
		DeviceOperationKind.SendConfig => NetTillerOperation.ConfigSend,
		DeviceOperationKind.GetConfig => NetTillerOperation.ConfigGet,
		DeviceOperationKind.TransferFile => NetTillerOperation.FileTransfer,
		DeviceOperationKind.DetectDeviceType => NetTillerOperation.Detect,
		DeviceOperationKind.Management => NetTillerOperation.Management,
		_ => throw new ArgumentOutOfRangeException(nameof(kind), "The operation kind is not defined."),
	};

	/// <inheritdoc/>
	public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(continuation);

		NetTillerOperationContext scopeContext = new(
			context.Host,
			context.Port,
			context.DeviceType,
			context.TransportName,
			context.EndpointSessionId,
			context.CredentialDomain,
			context.TelemetryName,
			context.NetworkTransport,
			context.OperationName,
			context.Access,
			context.Protocol);
		using NetTillerOperationScope scope = _telemetry.StartOperation(OperationFor(context.Kind), scopeContext, _logger);
		try
		{
			T result = await continuation(cancellationToken).ConfigureAwait(false);
			NoteSession(scope, context);
			scope.Succeeded();
			return result;
		}
		catch (Exception ex)
		{
			NoteSession(scope, context);
			if (context.FailureSecrets is { } secrets)
			{
				SecretMasker.NoteFailedCall(ex, secrets);
			}

			scope.Failed(ex, _classifier, context.FailureSecrets);
			throw;
		}
	}

	// An open and a one-shot operation lease their endpoint inside the pipeline, so its session is known only now.
	private static void NoteSession(NetTillerOperationScope scope, DeviceOperationContext context)
	{
		if (context.EndpointSessionId is { } sessionId)
		{
			scope.SessionOpened(sessionId);
		}
	}
}
