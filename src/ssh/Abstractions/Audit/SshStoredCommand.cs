// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Audit;

/// <summary>What may be stored of a command line, given the redactor of a server or a client.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshStoredCommand
{
	/// <summary>Gets what stands for a line of which nothing is stored.</summary>
	/// <value><c>[command not recorded]</c>.</value>
	public static string NotRecorded => "[command not recorded]";

	/// <summary>Gives the text to store for a command line.</summary>
	/// <param name="redactor">The redactor, or <see langword="null"/> to store the whole line.</param>
	/// <param name="command">The command line.</param>
	/// <param name="failed">What is told of the exception of a redactor that throws, or <see langword="null"/>.</param>
	/// <returns>
	/// <paramref name="command"/> without a redactor, else what it returns; <see cref="NotRecorded"/> when it throws or
	/// returns <see langword="null"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="command"/> is <see langword="null"/>.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A redactor is a plug-in; with one that fails, nothing of the line is stored.")]
	public static string Of(ISshCommandRedactor? redactor, string command, Action<Exception>? failed = null)
	{
		ArgumentNullException.ThrowIfNull(command);

		if (redactor is null)
		{
			return command;
		}

		try
		{
			return redactor.Redact(command) ?? NotRecorded;
		}
		catch (Exception exception)
		{
			failed?.Invoke(exception);

			return NotRecorded;
		}
	}
}
