// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>
/// The console of the process.
/// </summary>
internal sealed class ConsoleTerminal : ICliTerminal
{
	/// <inheritdoc />
	public bool IsInteractive => !Console.IsInputRedirected;

	/// <inheritdoc />
	public TextWriter Out => Console.Out;

	/// <inheritdoc />
	public TextWriter Error => Console.Error;

	/// <inheritdoc />
	public ValueTask<char[]?> ReadSecretAsync(string prompt, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
