// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Approvals.Services;

/// <summary>Reads what an address says.</summary>
internal static class ApprovalAddress
{
	/// <summary>Gets the path of an address, decoded, which tells one page from another.</summary>
	/// <param name="address">An absolute address.</param>
	/// <returns>The path.</returns>
	public static string PathOf(string address) => Uri.UnescapeDataString(new Uri(address).AbsolutePath);

	/// <summary>Reads one parameter of the query of an address.</summary>
	/// <param name="address">An absolute address.</param>
	/// <param name="name">The name of the parameter, compared ignoring case.</param>
	/// <returns>The decoded value of its first occurrence, or <see langword="null"/> when the address has none or an empty one.</returns>
	public static string? QueryValue(string address, string name)
	{
		foreach (string pair in new Uri(address).Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
		{
			string[] parts = pair.Split('=', 2);

			if (parts.Length == 2 && string.Equals(Uri.UnescapeDataString(parts[0]), name, StringComparison.OrdinalIgnoreCase))
			{
				string value = Uri.UnescapeDataString(parts[1].Replace('+', ' '));
				return value.Length == 0 ? null : value;
			}
		}

		return null;
	}
}
