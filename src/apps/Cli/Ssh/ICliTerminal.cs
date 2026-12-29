// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>
/// The terminal the tool talks to.
/// </summary>
internal interface ICliTerminal
{
	/// <summary>Gets whether a person types the input, so that a new passphrase is asked for twice.</summary>
	/// <value><see langword="false"/> when the input is redirected.</value>
	bool IsInteractive { get; }

	/// <summary>Gets the standard output.</summary>
	/// <value>Where results go.</value>
	TextWriter Out { get; }

	/// <summary>Gets the standard error.</summary>
	/// <value>Where usage, warnings and failures go.</value>
	TextWriter Error { get; }

	/// <summary>Asks for a passphrase or password, showing nothing that is typed.</summary>
	/// <param name="prompt">What is asked for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the secret, which the caller clears, or <see langword="null"/> when
	/// the input has ended.
	/// </returns>
	ValueTask<char[]?> ReadSecretAsync(string prompt, CancellationToken cancellationToken = default);
}
