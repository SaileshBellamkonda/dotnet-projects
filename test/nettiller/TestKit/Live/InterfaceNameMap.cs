// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// The vendor-name map of a simulated device: the names a vendor's CLI accepts for a port, abbreviations included (<c>Gi0/1</c>, <c>GigabitEthernet0/1</c>), mapped to the
/// Linux name the <see cref="IInterfaceState"/> knows (<c>eth1</c>), and the one canonical name the vendor prints for it.
/// </summary>
/// <remarks>Names match without regard to case, like the CLIs of the platforms that accept abbreviations.</remarks>
internal sealed class InterfaceNameMap
{
	private readonly Dictionary<string, (string LinuxName, string CanonicalName)> _byVendorName = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Adds a port.</summary>
	/// <param name="linuxName">The Linux name of the port.</param>
	/// <param name="canonicalName">The full name the vendor prints for the port.</param>
	/// <param name="aliases">The other names the vendor's CLI accepts for it.</param>
	/// <returns>This map, for chaining.</returns>
	public InterfaceNameMap Add(string linuxName, string canonicalName, params IReadOnlyList<string> aliases)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(linuxName);
		ArgumentException.ThrowIfNullOrWhiteSpace(canonicalName);
		ArgumentNullException.ThrowIfNull(aliases);

		_byVendorName[canonicalName] = (linuxName, canonicalName);
		foreach (string alias in aliases)
		{
			_byVendorName[alias] = (linuxName, canonicalName);
		}

		return this;
	}

	/// <summary>Resolves a name the way the vendor's CLI would.</summary>
	/// <param name="vendorName">The name as typed.</param>
	/// <param name="linuxName">The Linux name of the port.</param>
	/// <param name="canonicalName">The full name the vendor prints for the port.</param>
	/// <returns><see langword="true"/> when the name is one of the port's names.</returns>
	public bool TryResolve(string vendorName, out string linuxName, out string canonicalName)
	{
		ArgumentNullException.ThrowIfNull(vendorName);

		if (_byVendorName.TryGetValue(vendorName, out (string LinuxName, string CanonicalName) entry))
		{
			(linuxName, canonicalName) = entry;
			return true;
		}

		linuxName = string.Empty;
		canonicalName = vendorName;
		return false;
	}
}
