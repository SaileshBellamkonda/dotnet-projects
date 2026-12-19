// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Chooses the state sources for a device type: the registered sources, in the order the platform prefers.
/// </summary>
/// <remarks>
/// <para>
/// <b>Selection.</b> A device type with a preference list gets the registered sources the list names, in the order of the list; a name that no source answers to is skipped, and a list that names no registered source gives an
/// empty selection (an explicit preference is never replaced by "everything"). A device type without a list gets every registered source, in registration order. Names are compared ignoring case. When two registered
/// sources share a name, the one registered first is the source of that name, so the plugin that was added first decides.
/// </para>
/// <para>
/// <b>Device type key.</b> The device type is compared ignoring case and the white space around it, and it is the device type of the call, which names a platform and no protocol (see <see cref="NetTillerStateBuilderExtensions.UpdateStateSourceOrder"/>).
/// Aliases are not expanded: a list set for a platform name does not apply to its aliases. List the exact keys a host uses when it needs them.
/// </para>
/// <para>
/// <b>Resolving.</b> The registry is a singleton of the container, shared by every credential domain. <c>AddNetTiller</c> registers it, empty, so it resolves before any state source is registered
/// (<see cref="NetTillerStateBuilderExtensions.AddStateSource{TSource}"/>) and before any order is set (<see cref="NetTillerStateBuilderExtensions.UpdateStateSourceOrder"/>), and it lists what is registered later. It holds no
/// state records and calls no source. A source whose name is not valid fails its creation with an <see cref="InvalidOperationException"/> of fixed text.
/// </para>
/// <para>
/// The state-source seam is experimental (diagnostic <c>GBNP0002</c>): the registry may change, or go, in a minor release.
/// </para>
/// </remarks>
[Experimental("GBNP0002", Message = "The state-source seam is experimental: it has no state records yet and may change or be removed in a minor release.")]
public sealed class StateSourceRegistry
{
	/// <summary>The fixed text of a source whose name cannot be used.</summary>
	internal const string INVALID_NAME_MESSAGE = "A registered state source has a name that is not valid. A name has 1 to 64 letters, digits, dots, hyphens or underscores.";

	private readonly StateSourcePreferences _preferences;

	private readonly IStateSource[] _sources;

	/// <summary>Initializes a new instance of the <see cref="StateSourceRegistry"/> class.</summary>
	/// <param name="sources">The registered sources, in registration order.</param>
	/// <param name="preferences">The preference lists.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">A source has a name that is not valid; the message is fixed text.</exception>
	internal StateSourceRegistry(IEnumerable<IStateSource> sources, StateSourcePreferences preferences)
	{
		ArgumentNullException.ThrowIfNull(sources);
		ArgumentNullException.ThrowIfNull(preferences);

		List<IStateSource> distinct = [];
		HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
		foreach (IStateSource source in sources)
		{
			if (!FeatureNames.IsValidName(source.Name))
			{
				throw new InvalidOperationException(INVALID_NAME_MESSAGE);
			}

			if (names.Add(source.Name))
			{
				distinct.Add(source);
			}
		}

		_sources = [.. distinct];
		_preferences = preferences;
	}

	/// <summary>Gets the sources, in registration order, one per name.</summary>
	/// <value>Every registered source.</value>
	public IReadOnlyList<IStateSource> All => _sources;

	/// <summary>Chooses the sources for a device type.</summary>
	/// <param name="deviceType">The device type, as resolved by the driver registry (<c>cisco_ios</c>).</param>
	/// <returns>The sources in the order the platform prefers; see the remarks of the class.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="deviceType"/> is <see langword="null"/>.</exception>
	public IReadOnlyList<IStateSource> For(string deviceType)
	{
		ArgumentNullException.ThrowIfNull(deviceType);

		if (!_preferences.TryGet(deviceType, out string[]? names))
		{
			return _sources;
		}

		List<IStateSource> chosen = [];
		foreach (string name in names)
		{
			IStateSource? source = Array.Find(_sources, candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));
			if (source is not null && !chosen.Contains(source))
			{
				chosen.Add(source);
			}
		}

		return chosen;
	}
}
