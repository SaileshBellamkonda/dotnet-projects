// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Server.Separation.UserProcess;

/// <summary>The X authority file of a forwarded display, written in the process of the account by <c>xauth</c>.</summary>
/// <remarks>
/// <para>
/// The file is its own, in a new folder that only the account can read, so that the account's own authority file is not
/// touched and removing the folder removes the entry. The entry is given to <c>xauth</c> on its standard input
/// (<c>source -</c> of xauth(1)), not on its command line, which other users can read.
/// </para>
/// <para>Specification: RFC 4254 section 6.3.1.</para>
/// </remarks>
[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever fails, there is no file and the request is refused.")]
internal static class SshUserAuthorityFile
{
	private const string NAME = "Xauthority";

	private static readonly TimeSpan RunTime = TimeSpan.FromSeconds(10);

	/// <summary>Writes the entry under each name; <see langword="null"/> when it could not be written.</summary>
	public static async Task<string?> WriteAsync(string protocol, string cookie, string[] names, CancellationToken cancellationToken)
	{
		// The server has read these from the request; a line of xauth takes no other words from them.
		if (!IsWord(protocol) || !IsWord(cookie) || names.Length is 0 or > 4 || !names.All(IsWord))
		{
			return null;
		}

		string folder = Path.Combine(Path.GetTempPath(), "sshx11" + RandomNumberGenerator.GetHexString(24, lowercase: true));
		string path = Path.Combine(folder, NAME);
		bool written = false;

		try
		{
			if (!OperatingSystem.IsLinux())
			{
				return null;
			}

			_ = Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
			using CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			bound.CancelAfter(RunTime);
			using Process process = Process.Start(new ProcessStartInfo("xauth", ["-q", "-f", path, "source", "-"])
			{
				RedirectStandardInput = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
			})!;

			try
			{
				foreach (string name in names)
				{
					await process.StandardInput.WriteLineAsync($"add {name} {protocol} {cookie}".AsMemory(), bound.Token).ConfigureAwait(false);
				}

				process.StandardInput.Close();
				Task drained = Task.WhenAll(
					process.StandardOutput.ReadToEndAsync(bound.Token),
					process.StandardError.ReadToEndAsync(bound.Token));
				await process.WaitForExitAsync(bound.Token).ConfigureAwait(false);
				await drained.ConfigureAwait(false);
				written = process.ExitCode == 0 && new FileInfo(path) is { Exists: true, Length: > 0 };
			}
			finally
			{
				if (!process.HasExited)
				{
					process.Kill();
				}
			}

			return written ? path : null;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			return null;
		}
		finally
		{
			if (!written)
			{
				Remove(folder);
			}
		}
	}

	/// <summary>Removes the file of a writing once it has ended.</summary>
	public static async Task RemoveAsync(Task<string?> written)
	{
		try
		{
			if (await written.ConfigureAwait(false) is { } path && Path.GetDirectoryName(path) is { } folder)
			{
				Remove(folder);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// Nothing was written.
		}
	}

	private static bool IsWord(string word) =>
		word.Length is > 0 and <= 1024
			&& word.All(static letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '_' or '.' or ':' or '/');

	private static void Remove(string folder)
	{
		try
		{
			if (Directory.Exists(folder))
			{
				Directory.Delete(folder, recursive: true);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// What the system does not let go stays; only the account can read it.
		}
	}
}
