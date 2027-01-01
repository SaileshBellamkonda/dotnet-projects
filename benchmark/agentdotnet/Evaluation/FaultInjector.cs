// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Puts a fault into a tree.
/// </summary>
internal static class FaultInjector
{
	/// <summary>
	/// Replaces the text of the fault, leaving every other byte of the file as it was.
	/// </summary>
	/// <param name="tree">The root of the tree to change.</param>
	/// <param name="fault">The fault.</param>
	/// <returns>The bytes of the file before the change.</returns>
	/// <exception cref="InvalidDataException">
	/// Thrown when the file is not in the tree or the text does not occur in it exactly once.
	/// </exception>
	public static byte[] Apply(string tree, Fault fault)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(tree);
		ArgumentNullException.ThrowIfNull(fault);

		string path = Path.GetFullPath(fault.File, tree);
		if (!PathScope.Contains(tree, path) || !File.Exists(path))
		{
			throw new InvalidDataException($"Fault '{fault.Id}': '{fault.File}' is not a file of the tree.");
		}

		byte[] original = File.ReadAllBytes(path);
		byte[] text = Encoding.UTF8.GetBytes(fault.Text);
		int start = text.Length == 0 ? -1 : original.AsSpan().IndexOf(text);
		if (start < 0 || original.AsSpan(start + 1).IndexOf(text) >= 0)
		{
			throw new InvalidDataException($"Fault '{fault.Id}': its text does not occur exactly once in '{fault.File}'.");
		}

		File.WriteAllBytes(path, [.. original.AsSpan(0, start), .. Encoding.UTF8.GetBytes(fault.Replacement), .. original.AsSpan(start + text.Length)]);
		return original;
	}
}
