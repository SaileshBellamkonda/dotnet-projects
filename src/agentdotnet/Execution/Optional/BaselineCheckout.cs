// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;

using GoldBull.AgentDotNet.Execution.Changes;
using GoldBull.AgentDotNet.Execution.Diagnostics;
using GoldBull.AgentDotNet.Execution.Processes;

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// A temporary clone of the workspace at the baseline commit, removed when disposed.
/// </summary>
/// <remarks>
/// The clone borrows the objects of the workspace and changes nothing in it. Submodules are not checked out.
/// </remarks>
internal sealed class BaselineCheckout : IDisposable
{
	private BaselineCheckout(string root) => Root = root;

	public string Root { get; }

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the returned checkout; otherwise it is disposed here.")]
	public static async Task<(BaselineCheckout? Checkout, string? Problem)> CreateAsync(
		string workspaceRoot,
		string baselineRef,
		string folder,
		CancellationToken cancellationToken = default)
	{
		// Git would read such a ref as an option.
		if (string.IsNullOrWhiteSpace(baselineRef) || baselineRef.StartsWith('-'))
		{
			return (null, $"'{baselineRef}' is not a usable base ref.");
		}

		if (ProgramLocator.Find("git", workspaceRoot) is not string git)
		{
			return (null, "The program 'git' was not found.");
		}

		BaselineCheckout checkout = new(Path.Join(folder, Guid.NewGuid().ToString("N")[..8]));
		bool done = false;
		try
		{
			string commit = (await GitChangeSource.RunAsync(
				git,
				workspaceRoot,
				["rev-parse", "--verify", "--end-of-options", baselineRef + "^{commit}"],
				cancellationToken).ConfigureAwait(false)).Trim();
			Directory.CreateDirectory(folder);
			_ = await GitChangeSource.RunAsync(
				git,
				workspaceRoot,
				["clone", "--quiet", "--shared", "--no-checkout", "--", workspaceRoot, checkout.Root],
				cancellationToken).ConfigureAwait(false);
			_ = await GitChangeSource.RunAsync(git, checkout.Root, ["checkout", "--quiet", "--detach", commit], cancellationToken)
				.ConfigureAwait(false);
			done = true;
			return (checkout, null);
		}
		catch (Exception exception) when (exception is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
		{
			return (null, SecretRedactor.Redact(exception.Message));
		}
		finally
		{
			if (!done)
			{
				checkout.Dispose();
			}
		}
	}

	public void Dispose()
	{
		try
		{
			if (!Directory.Exists(Root))
			{
				return;
			}

			// Git marks some of its files read-only, which Windows does not delete.
			foreach (string file in Directory.EnumerateFiles(Root, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
			{
				File.SetAttributes(file, FileAttributes.Normal);
			}

			Directory.Delete(Root, recursive: true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// What cannot be removed stays in the state folder.
		}
	}
}
