// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Detection;
using GoldBull.NetTiller.Core.Endpoints;
using GoldBull.NetTiller.Core.Operations;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.RestConf;

internal sealed partial class RestConfClient
{
	[LoggerMessage(EventId = 7201, EventName = "RestConfDeviceTypeUnknown", Level = LogLevel.Warning, Message = "The YANG library of the device could not be read, so the device type is unknown.")]
	private static partial void DeviceTypeUnknown(ILogger logger);

	/// <inheritdoc/>
	public async Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);

		// The type is what is asked for, so a target need not name one.
		DeviceTarget probed = string.IsNullOrWhiteSpace(target.DeviceType) ? target with { DeviceType = RestConfDetectionTable.FALLBACK } : target;
		RestConfOptions options = Options;

		// What the device failed with, to be told from a refusal by governance, which is thrown.
		Exception? unreadable = null;
		async ValueTask<T> ReadAsync<T>(Func<ValueTask<T>> read)
		{
			try
			{
				return await read().ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is (DeviceConnectionException and not DeviceAuthenticationException) or DeviceProtocolException or DeviceReadException)
			{
				unreadable = ex;
				throw;
			}
		}

		DeviceEndpointRequest request = CreateEndpointRequest(probed);
		DeviceEndpointConnect connect = request.Connect;
		request = request with
		{
			FailOpenOnLeaseStoreFailure = true,
			Connect = (context, token) => ReadAsync(() => connect(context, token)),
		};

		try
		{
			DeviceOperationOutcome<DeviceTypeDetectionResult> outcome = await Runner.RunAsync(
				request,
				RestConfOperations.Detect(),
				(scope, token) => ReadAsync(async () => RestConfDetectionTable.Match(
					(await RestConfCapabilityReader.ReadLibraryAsync(scope.Connection<RestConfConnection>(), options, token).ConfigureAwait(false)).Modules,
					options.DetectionModules)),
				cancellationToken).ConfigureAwait(false);
			DeviceTypeDetectionResult result = outcome.Value!;
			if (result.BestMatch is null)
			{
				DeviceTypeUnknown(Logger);
			}

			return result;
		}
		catch (Exception ex) when (ReferenceEquals(ex, unreadable))
		{
			DeviceTypeUnknown(Logger);
			return new([], BestMatch: null, BestAccuracy: 0);
		}
	}
}
