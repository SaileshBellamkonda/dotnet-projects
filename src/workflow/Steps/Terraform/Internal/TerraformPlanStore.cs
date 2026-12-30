// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Steps.Terraform.Internal;

/// <summary>The folder of the saved plans, which hold secrets.</summary>
internal static partial class TerraformPlanStore
{
	/// <summary>The end of the name of a plan file that an apply has taken.</summary>
	public const string CLAIMED = ".applying";

	private const UnixFileMode OTHERS = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
		| UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

	/// <summary>
	/// Gets the name of a plan file without its extension. It holds a hash of what the plan was made for, so that a call for anything else does not
	/// find it, also where registrations share the folder.
	/// </summary>
	/// <param name="directory">The plan folder.</param>
	/// <param name="id">The identifier of the plan.</param>
	/// <param name="madeFor">The options name, the workspace, its resolved directory and the workflow instance.</param>
	/// <returns>The path.</returns>
	public static string PathOf(string directory, string id, params ReadOnlySpan<string> madeFor)
	{
		StringBuilder binding = new();
		foreach (string part in madeFor)
		{
			// With its length, so that no two lists give the same text
			_ = binding.Append(part.Length).Append(':').Append(part);
		}

		return Path.Join(Path.GetFullPath(directory), $"{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(binding.ToString())))}.{id}");
	}

	/// <summary>Creates the folder for the account of the worker only, or refuses one that others can reach or that another account owns.</summary>
	/// <param name="directory">The plan folder.</param>
	/// <exception cref="InvalidOperationException">Others can read or write the folder, or it belongs to another account.</exception>
	public static void EnsurePrivate(string directory)
	{
		if (OperatingSystem.IsWindows())
		{
			Restrict(Directory.CreateDirectory(directory));
			return;
		}

		DirectoryInfo folder = Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		if ((folder.UnixFileMode & OTHERS) != 0)
		{
			throw new InvalidOperationException("The PlanDirectory can be reached by other accounts: remove their rights (chmod 700).");
		}

		try
		{
			// There is no call that names the owner, but only the owner, or root, may set the mode, here to what it is
			File.SetUnixFileMode(folder.FullName, folder.UnixFileMode);
		}
		catch (UnauthorizedAccessException)
		{
			throw new InvalidOperationException("The PlanDirectory belongs to another account.");
		}
	}

	/// <summary>Removes the plan and variable files that are older than the retention, and nothing else.</summary>
	/// <param name="options">The options of the registration.</param>
	/// <param name="clock">Says what time it is.</param>
	public static void RemoveExpired(TerraformStepOptions options, TimeProvider clock)
	{
		DateTime limit = clock.GetUtcNow().UtcDateTime - options.PlanRetention;
		foreach (FileInfo file in new DirectoryInfo(options.PlanDirectory).EnumerateFiles())
		{
			if (OwnFile().IsMatch(file.Name) && file.LastWriteTimeUtc < limit)
			{
				Delete(file.FullName);
			}
		}
	}

	/// <summary>Does the same as <see cref="RemoveExpired"/> at the start of the host, where a folder that is not there or cannot be read is no failure.</summary>
	/// <param name="options">The options of the registration.</param>
	/// <param name="clock">Says what time it is.</param>
	public static void RemoveExpiredQuietly(TerraformStepOptions options, TimeProvider clock)
	{
		if (!Path.IsPathFullyQualified(options.PlanDirectory) || !Directory.Exists(options.PlanDirectory))
		{
			return;
		}

		try
		{
			RemoveExpired(options, clock);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The next plan tries again and reports what is wrong
		}
	}

	/// <summary>Deletes a file if the system lets it.</summary>
	/// <param name="path">The file.</param>
	public static void Delete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The retention removes it later; failing the step for this would invite a second run
		}
	}

	[SupportedOSPlatform("windows")]
	private static void Restrict(DirectoryInfo folder)
	{
		DirectorySecurity security = new();
		security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		using WindowsIdentity identity = WindowsIdentity.GetCurrent();
		security.AddAccessRule(new FileSystemAccessRule(
			identity.User!, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
			PropagationFlags.None, AccessControlType.Allow));
		folder.SetAccessControl(security);
	}

	[GeneratedRegex(@"^[0-9a-f]{64}\.[0-9a-f]{32}\.(tfplan(\.applying)?|tfvars\.json)\z", RegexOptions.CultureInvariant)]
	private static partial Regex OwnFile();
}
