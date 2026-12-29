// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

using GoldBull.NetTiller.Core.Detection;
using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <content>The detection of the device type.</content>
internal sealed partial class NetConfClient
{
	private const string LIBRARY_NAMESPACE = "urn:ietf:params:xml:ns:yang:ietf-yang-library";

	// The capability of a server with a YANG library: version 1.1 for RFC 8525 (RFC 8526 section 2), 1.0 for RFC 7895 (RFC 7950 section 5.6.4).
	private const string LIBRARY_CAPABILITY = "urn:ietf:params:netconf:capability:yang-library:";

	private const int MAX_MODULES = 4096;

	private const int MAX_NAME_LENGTH = 256;

	// Only the names are asked for (RFC 6241 section 6.2.4), which keeps the reply far shorter than the whole library.
	private static readonly NetConfFilter _library = new()
	{
		Subtree = $"<yang-library xmlns=\"{LIBRARY_NAMESPACE}\"><module-set><module><name/></module></module-set></yang-library>",
	};

	private static readonly NetConfFilter _modulesState = new()
	{
		Subtree = $"<modules-state xmlns=\"{LIBRARY_NAMESPACE}\"><module><name/><conformance-type/></module></modules-state>",
	};

	/// <inheritdoc/>
	public async Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);

		// The type is what is asked for, so a target need not name one.
		DeviceTarget probed = string.IsNullOrWhiteSpace(target.DeviceType) ? target with { DeviceType = NetConfDetectionTable.FALLBACK } : target;

		// What the device failed with, to be told from a refusal by governance, which is thrown.
		Exception? unreadable = null;
		async ValueTask<T> ReadAsync<T>(Func<ValueTask<T>> read)
		{
			try
			{
				return await read().ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is NetTillerException and not (DeviceAuthenticationException or DeviceHostKeyException))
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
				NetConfOperations.Detect(),
				(scope, token) => ReadAsync(async () =>
				{
					using NetConfTranscriptRecorder.Recording recording = NetConfTranscriptRecorder.Use(scope);
					HashSet<string> modules = await ModulesAsync(scope.Connection<NetConfConnection>().Session, token).ConfigureAwait(false);
					return NetConfDetectionTable.Match(modules, Options.DetectionModules);
				}),
				cancellationToken).ConfigureAwait(false);
			DeviceTypeDetectionResult result = outcome.Value!;
			if (result.BestMatch is null)
			{
				LogUnknownType();
			}

			return result;
		}
		catch (Exception ex) when (ReferenceEquals(ex, unreadable))
		{
			LogUnknownType();
			return new([], BestMatch: null, BestAccuracy: 0);
		}
	}

	private void LogUnknownType()
	{
		if (services.GetService<ILoggerFactory>() is { } factory)
		{
			NetConfLog.DeviceTypeUnknown(factory.CreateLogger<NetConfClient>());
		}
	}

	// The modules that the hello advertises (RFC 6020 section 5.6.4) and those of the YANG library, where the device has one.
	private static async Task<HashSet<string>> ModulesAsync(NetConfSession session, CancellationToken cancellationToken)
	{
		HashSet<string> modules = new(session.Capabilities.Models.Select(static model => model.Name), StringComparer.Ordinal);
		string? version = session.Capabilities.Capabilities
			.Where(static uri => uri.StartsWith(LIBRARY_CAPABILITY, StringComparison.Ordinal))
			.Select(static uri => uri[LIBRARY_CAPABILITY.Length..].Split('?')[0])
			.Max(StringComparer.Ordinal);
		if (version is null)
		{
			return modules;
		}

		string data;
		try
		{
			data = (await session.GetAsync(version == "1.0" ? _modulesState : _library, cancellationToken).ConfigureAwait(false)).Xml!;
		}
		catch (NetTillerException ex) when (ex.GetNetConfErrors().Count > 0)
		{
			// The device answered and refused, for one an account that may not read it (RFC 8341); what the hello says still holds.
			return modules;
		}

		XNamespace library = LIBRARY_NAMESPACE;
		IEnumerable<XElement> listed = XElement.Parse(data).Descendants(library + "module")
			.Where(module => module.Element(library + "conformance-type")?.Value.Trim() != "import");
		foreach (string? name in listed.Select(module => module.Element(library + "name")?.Value.Trim()))
		{
			if (modules.Count < MAX_MODULES && name is { Length: > 0 and <= MAX_NAME_LENGTH })
			{
				_ = modules.Add(name);
			}
		}

		return modules;
	}
}
