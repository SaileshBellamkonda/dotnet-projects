// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>
/// Recognizes the platform of a device by the signatures that the platforms of a <see cref="DeviceDriverRegistry"/> carry (<see cref="PlatformDescriptor.Detection"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Where the data lives.</b> A signature is a fact about a platform, so it is part of the description of the platform and travels with it: a platform that is registered brings its signatures, and the
/// platform a signature names is always a registered one. This class holds no table of its own; it builds its plan from the registry once, on first use.
/// </para>
/// <para>
/// <b>Order of the commands.</b> <c>show version</c>, which most command line interfaces answer, is sent first when a signature uses it. The others follow by the highest priority among their signatures,
/// and commands of equal priority in ordinal order of their text. The commands of a hinted platform go before all others, in the same order among themselves.
/// </para>
/// <para>
/// <b>Safety.</b> The commands are read-only commands of the signatures; no line that changes the configuration is ever written. Each read is bounded
/// in time and in characters, so is the whole run, and a probe that runs out of either is judged as far as it got, not thrown. No message of this class holds text of the device.
/// </para>
/// <para>
/// <b>A default group.</b> The first <c>AddNetTiller</c> of a service collection selects this detector for the default domain (<see cref="DetectorBuilderExtensions.UseSignatureDetector"/>), unless the application registered a detector before it, and the
/// feature catalog lists the selection under the owner of NetTiller.Core. It is an exclusive default: <c>RemoveDefaults</c> leaves it, and a detector that the host selects afterwards (<see cref="DetectorBuilderExtensions.UseDeviceTypeDetector{T}"/>)
/// replaces it, which the catalog records as a replacement with information only.
/// </para>
/// </remarks>
public sealed partial class SignatureDeviceTypeDetector : IDeviceTypeDetector
{
	private const string GENERIC_PLATFORM = "generic";

	// The command that most command line interfaces answer: sent first, it recognizes most devices without the wait for commands they do not know.
	private const string VERSION_COMMAND = "show version";

	private readonly DeviceDriverRegistry _registry;

	private readonly TimeProvider _time;

	private readonly Lazy<Plan> _plan;

	/// <summary>Initializes a new instance of the <see cref="SignatureDeviceTypeDetector"/> class.</summary>
	/// <param name="registry">The registry whose platforms carry the signatures.</param>
	/// <param name="timeProvider">The clock that bounds the whole run, or <see langword="null"/> for the system clock.</param>
	/// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
	public SignatureDeviceTypeDetector(DeviceDriverRegistry registry, TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(registry);

		_registry = registry;
		_time = timeProvider ?? TimeProvider.System;
		_plan = new Lazy<Plan>(() => Plan.Build(registry), LazyThreadSafetyMode.ExecutionAndPublication);
	}

	/// <inheritdoc/>
	public Task<DeviceTypeDetectionResult> DetectAsync(DeviceSession session, string? hintedDeviceType, DeviceTypeDetectionOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(options);

		PlatformDescriptor? hint = ResolveHint(hintedDeviceType);
		return session.RunProbesAsync((channel, token) => DetectCoreAsync(channel, hint, options, token), cancellationToken);
	}

	private PlatformDescriptor? ResolveHint(string? hintedDeviceType) =>
		_registry.TryResolve(hintedDeviceType, out DeviceDriver? driver) && !string.Equals(driver.Platform.Name, GENERIC_PLATFORM, StringComparison.Ordinal)
			? driver.Platform
			: null;

	// What the device prints at login is heard first, because it costs no command; then the setup of the hinted platform, then the probes.
	private async ValueTask<DeviceTypeDetectionResult> DetectCoreAsync(ProbeChannel channel, PlatformDescriptor? hint, DeviceTypeDetectionOptions options, CancellationToken cancellationToken)
	{
		Plan plan = _plan.Value;
		Run run = new(channel, plan.Greetings, options, _time);

		// Without a signature nothing can be recognized, so the device is not even waited for.
		if (plan.Greetings.Length == 0 && plan.Probes.Length == 0)
		{
			return run.Result();
		}

		await run.ListenAsync(cancellationToken).ConfigureAwait(false);

		if (hint is not null && plan.Probes.Length > 0)
		{
			foreach (SetupStep step in hint.Setup)
			{
				if (!run.CanSend)
				{
					break;
				}

				await run.AskAsync(step.Command, [], cancellationToken).ConfigureAwait(false);
			}
		}

		foreach (Probe probe in plan.ProbesFor(hint?.Name))
		{
			if (!run.CanSend)
			{
				break;
			}

			await run.AskAsync(probe.Command, probe.Rules, cancellationToken).ConfigureAwait(false);
		}

		return run.Result();
	}

	// One signature of one platform.
	private sealed record Rule(string Platform, string Pattern, RegexOptions Options, int Priority);

	// One command and every signature that is judged against its reply.
	private sealed record Probe(string Command, Rule[] Rules);

	private sealed class Plan
	{
		private Plan(Rule[] greetings, Probe[] probes)
		{
			Greetings = greetings;
			Probes = probes;
		}

		/// <summary>Gets the signatures on the login text.</summary>
		internal Rule[] Greetings { get; }

		/// <summary>Gets the probes, <c>show version</c> first, then by the highest signature priority, and commands of equal priority in ordinal order.</summary>
		internal Probe[] Probes { get; }

		internal static Plan Build(DeviceDriverRegistry registry)
		{
			List<(DetectionSignature Signature, Rule Rule)> found = [];
			foreach (string deviceType in registry.DeviceTypes)
			{
				// Every registered key names a platform, so the lookup cannot fail. A platform is taken once, under its own name: one that is left only under another key cannot be reported.
				_ = registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform);
				if (string.Equals(deviceType, platform!.Name, StringComparison.OrdinalIgnoreCase))
				{
					found.AddRange(platform.Detection.Select(signature => (signature, new Rule(platform.Name, signature.Pattern, signature.Options, signature.Priority))));
				}
			}

			Rule[] greetings = [.. found.Where(static entry => entry.Signature.Source == DetectionSource.LoginText).Select(static entry => entry.Rule)];
			Probe[] probes =
			[
				.. found
					.Where(static entry => entry.Signature.Source == DetectionSource.Command)
					.GroupBy(static entry => entry.Signature.Command, static entry => entry.Rule, StringComparer.Ordinal)
					.Select(static group => new Probe(group.Key, [.. group]))
					.OrderByDescending(static probe => string.Equals(probe.Command, VERSION_COMMAND, StringComparison.Ordinal))
					.ThenByDescending(static probe => probe.Rules.Max(static rule => rule.Priority))
					.ThenBy(static probe => probe.Command, StringComparer.Ordinal),
			];

			return new Plan(greetings, probes);
		}

		/// <summary>Gets the probes in the order of a run.</summary>
		/// <param name="hinted">The name of the hinted platform, whose probes go first, or <see langword="null"/>.</param>
		/// <returns>Every probe once.</returns>
		internal IEnumerable<Probe> ProbesFor(string? hinted) =>
			Probes.OrderByDescending(probe => probe.Rules.Any(rule => string.Equals(rule.Platform, hinted, StringComparison.Ordinal)));
	}
}
