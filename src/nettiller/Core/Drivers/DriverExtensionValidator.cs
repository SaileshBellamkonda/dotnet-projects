// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// Reports the problems of the extensions attached to the platforms of the driver registry, and the driver operations that a registry of the application leaves unused, when the options of NetTiller are validated, so that a host
/// that validates on start fails to start and every other host fails at the first use of the client.
/// </summary>
/// <remarks>
/// <para>
/// The problems belong to the container, not to a credential domain, so every named and unnamed instance of <see cref="NetTillerOptions"/> reports all of them, as <see cref="FeatureValidator"/> does. They
/// are those of <see cref="DeviceDriverRegistry.VerifyExtensions"/>: an extension attached to a platform that no driver of the registry is registered under, a key whose driver describes another platform, and a key of a
/// platform with two different values attached.
/// </para>
/// <para>
/// When the application registered its own registry, which is used as it is, every driver operation that a verb recorded in the feature log (a record on the seam of the drivers or of the data attached to them) is left unused:
/// the verbs change what NetTiller builds, and NetTiller builds nothing then. That is a second message, which counts the operations, because a host that registered a registry and still called the verbs would otherwise get the
/// drivers it did not ask for and no word about it. The container tells the cases apart by the registry factory of NetTiller, which marks the feature log when it runs.
/// </para>
/// <para>
/// The validator takes the registry from the container, which creates it from the driver model and marks the log, before this class reads the mark. It is registered once, next to
/// <see cref="NetTillerOptionsValidator"/>.
/// </para>
/// </remarks>
/// <param name="registry">The driver registry of the container.</param>
/// <param name="log">The feature log of the container, or <see langword="null"/> when no verb wrote to it.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<NetTillerOptions>, so it is not actually unused.")]
internal sealed class DriverExtensionValidator(DeviceDriverRegistry registry, FeatureLog? log = null) : IValidateOptions<NetTillerOptions>
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, NetTillerOptions options)
	{
		List<string> problems = [];
		int unused = log is null || log.DriverRegistryComposed ? 0 : log.History.Count(static record => IsDriverSeam(record.Seam));
		if (unused > 0)
		{
			problems.Add(
				$"{unused} driver operation(s) were recorded, but the DeviceDriverRegistry in this container was registered by the application and is used as it is, so none of them applies. Remove that registration, or build that registry with the same drivers.");
		}

		problems.AddRange(registry.VerifyExtensions());
		return problems.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(problems);
	}

	private static bool IsDriverSeam(string seam) =>
		string.Equals(seam, FeatureSeams.DRIVER, StringComparison.OrdinalIgnoreCase) || string.Equals(seam, FeatureSeams.PLATFORM_DATA, StringComparison.OrdinalIgnoreCase);
}
