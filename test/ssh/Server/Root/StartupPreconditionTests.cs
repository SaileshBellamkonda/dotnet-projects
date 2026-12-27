// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Root;

/// <summary>A separated server does not start on a system that cannot keep its processes apart.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
public sealed class StartupPreconditionTests : IDisposable
{
	private const UnixFileMode OWNER_ONLY = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
	private const UnixFileMode READ_BY_ALL = OWNER_ONLY | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

	// Outside the application folder, which every test checks as a whole.
	private readonly string _folder = RootSupport.FolderOfRoot();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose()
	{
		if (Directory.Exists(_folder))
		{
			Directory.Delete(_folder, recursive: true);
		}
	}

	/// <summary>TC-SEPARATION-069: without root the start is refused, and the reason said.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-069")]
	public async Task StartupPrecondition_WithoutRoot_DoesNotStart()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux() && !Environment.IsPrivilegedProcess, "Needs Linux without root.");

		OptionsValidationException refused = await Assert.ThrowsAsync<OptionsValidationException>(async () =>
		{
			await using ServerHost host = await ServerHost.StartAsync(
				Token,
				// Last, over what a test authority sets: the remote one keeps the identity.
				static builder => builder.Services.PostConfigure<SshServerSeparationOptions>(static options =>
					(options.Enabled, options.KeepsIdentity) = (true, false)));
		});

		Assert.Contains("A separated server has to run as root.", refused.Failures);
	}

	/// <summary>TC-SEPARATION-070: a system that fits has nothing to say.</summary>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-070")]
	public void StartupPrecondition_ProtectedSystem_Passes()
	{
		RootSupport.SkipUnlessRoot();
		SshServerSeparationOptions options = Options();
		options.HostKeyFiles.Add(Make("key", OWNER_ONLY));

		Assert.Empty(SshLinuxPreconditions.Check(options));
	}

	/// <summary>TC-SEPARATION-071: each account and service file that does not fit has a message of its own.</summary>
	/// <param name="account">The service account.</param>
	/// <param name="service">The PAM service.</param>
	/// <param name="message">A part of the one message.</param>
	[Theory]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-071")]
	[InlineData("goldbull-nobody-here", "goldbull-ssh", "The service account 'goldbull-nobody-here' does not exist.")]
	[InlineData("root", "goldbull-ssh", "The service account 'root' is privileged.")]
	[InlineData("goldbull-rootgroup", "goldbull-ssh", "The service account 'goldbull-rootgroup' is privileged.")]
	[InlineData("goldbull-ssh", "goldbull-ssh-absent", "The PAM service file '/etc/pam.d/goldbull-ssh-absent' is missing")]
	[InlineData("goldbull-ssh", "goldbull-ssh-open", "The PAM service file '/etc/pam.d/goldbull-ssh-open' is not protected")]
	[InlineData("goldbull-ssh", "../passwd", "The name of the PAM service of a separated server is not a file name.")]
	[InlineData("goldbull-ssh", ".", "The name of the PAM service of a separated server is not a file name.")]
	[InlineData("goldbull-ssh", "..", "The name of the PAM service of a separated server is not a file name.")]
	[InlineData("goldbull-ssh", "goldbull-ssh-folder", "The PAM service file '/etc/pam.d/goldbull-ssh-folder' is not a regular file.")]
	[InlineData("nobody", "goldbull-ssh", "The service account 'nobody' is nobody")]
	[InlineData("goldbull-borrowed", "goldbull-ssh", "The primary group of the service account 'goldbull-borrowed' is not its own.")]
	[InlineData("goldbull-shared", "goldbull-ssh", "The primary group of the service account 'goldbull-shared' is not its own.")]
	[InlineData("goldbull-member", "goldbull-ssh", "The service account 'goldbull-member' is a member of other groups.")]
	public void StartupPrecondition_AccountOrService_IsRefused(string account, string service, string message)
	{
		RootSupport.SkipUnlessRoot();
		SshServerSeparationOptions options = Options();
		options.ServiceAccount = account;
		options.PamService = service;

		Assert.Contains(message, Assert.Single(SshLinuxPreconditions.Check(options)), StringComparison.Ordinal);
	}

	/// <summary>TC-SEPARATION-072: a program, a folder or a host key that others can change or read is refused.</summary>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-072")]
	public void StartupPrecondition_UnprotectedFiles_AreRefused()
	{
		RootSupport.SkipUnlessRoot();

		// The program itself.
		SshServerSeparationOptions options = Options();
		options.Command = new SshNetworkCommand(Make("writable", READ_BY_ALL | UnixFileMode.OtherWrite), []);
		Assert.StartsWith("The program of the server", Assert.Single(SshLinuxPreconditions.Check(options)), StringComparison.Ordinal);

		// A folder above it: /tmp can be written by everybody.
		string loose = Path.Combine("/tmp", "goldbull-ssh-" + Guid.NewGuid().ToString("N"));
		File.WriteAllText(loose, "");
		File.SetUnixFileMode(loose, READ_BY_ALL);
		string link = Path.Combine(_folder, "link");

		try
		{
			options.Command = new SshNetworkCommand(loose, []);
			Assert.StartsWith("The folder '/tmp' of the program of the server", Assert.Single(SshLinuxPreconditions.Check(options)), StringComparison.Ordinal);

			// A protected link that leads there is no better.
			_ = File.CreateSymbolicLink(link, loose);
			options.Command = new SshNetworkCommand(link, []);
			Assert.StartsWith("The folder '/tmp'", Assert.Single(SshLinuxPreconditions.Check(options)), StringComparison.Ordinal);
		}
		finally
		{
			File.Delete(loose);
		}

		// An assembly that the program is given.
		options.Command = new SshNetworkCommand(RootSupport.HostPath, [Make("assembly", READ_BY_ALL | UnixFileMode.GroupWrite)]);
		Assert.Contains("/assembly' is not protected", Assert.Single(SshLinuxPreconditions.Check(options)), StringComparison.Ordinal);

		// A host key that others can read, one that is another's, and one that is not there.
		options = Options();
		options.HostKeyFiles.Add(Make("readable", READ_BY_ALL));
		Assert.StartsWith("The host key file", Assert.Single(SshLinuxPreconditions.Check(options)), StringComparison.Ordinal);
		options.HostKeyFiles[0] = Path.Combine(_folder, "absent");
		Assert.Contains("is missing", Assert.Single(SshLinuxPreconditions.Check(options)), StringComparison.Ordinal);
	}

	/// <summary>
	/// TC-SEPARATION-117: a host key file added through the builder is checked: one of another owner and one that others can
	/// read are refused. sshd refuses the same of its host keys (sshd(8), FILES).
	/// </summary>
	/// <param name="owner">The account that owns the file.</param>
	/// <param name="mode">The mode of the file.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-117")]
	[InlineData("goldbull-ssh", OWNER_ONLY)]
	[InlineData("root", READ_BY_ALL)]
	public async Task StartupPrecondition_AddedHostKeyFileNotProtected_IsRefused(string owner, UnixFileMode mode)
	{
		RootSupport.SkipUnlessRoot();
		string key = Make("key", mode);
		Assert.Equal(0, await RootSupport.RunAsync("chown", [owner, key], Token));
		ServiceCollection services = new();
		services.AddSshServer().AddHostKeyFile("precondition-tests", "key", key);
		await using ServiceProvider provider = services.BuildServiceProvider();

		SshServerSeparationOptions separation = provider.GetRequiredService<IOptions<SshServerSeparationOptions>>().Value;
		separation.Command = Options().Command;

		Assert.Contains($"'{key}' is not protected", Assert.Single(SshLinuxPreconditions.Check(separation)), StringComparison.Ordinal);
	}

	/// <summary>TC-SEPARATION-076: every file of the application folder counts, not the program alone.</summary>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-076")]
	public void StartupPrecondition_FileBesideTheProgram_IsRefused()
	{
		RootSupport.SkipUnlessRoot();
		SshServerSeparationOptions options = Options();
		options.Command = new SshNetworkCommand(Make("app/program", READ_BY_ALL), []);
		string assembly = Make("app/lib/library.dll", READ_BY_ALL);
		Assert.Empty(SshLinuxPreconditions.Check(options));

		// An assembly that the group can write, and one that another account owns.
		File.SetUnixFileMode(assembly, READ_BY_ALL | UnixFileMode.GroupWrite);
		Assert.StartsWith($"The file of the application '{assembly}' is not protected", Assert.Single(SshLinuxPreconditions.Check(options)), StringComparison.Ordinal);
		File.SetUnixFileMode(assembly, READ_BY_ALL);

		// A link to a file that others can change.
		string target = Make("elsewhere/configuration.json", READ_BY_ALL | UnixFileMode.OtherWrite);
		_ = File.CreateSymbolicLink(Path.Combine(_folder, "app", "program.runtimeconfig.json"), target);
		Assert.StartsWith("The file of the application", Assert.Single(SshLinuxPreconditions.Check(options)), StringComparison.Ordinal);

		// More files than are looked at.
		File.SetUnixFileMode(target, READ_BY_ALL);
		Assert.Contains("has too many files", Assert.Single(SshLinuxPreconditions.Check(options, mostFiles: 1)), StringComparison.Ordinal);
	}

	/// <summary>TC-SEPARATION-077: the files of the runtime that <c>dotnet app.dll</c> uses count too.</summary>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-077")]
	public void StartupPrecondition_FileOfTheRuntime_IsRefused()
	{
		RootSupport.SkipUnlessRoot();
		SshServerSeparationOptions options = Options();
		options.Command = new SshNetworkCommand(Make("root/dotnet", READ_BY_ALL), [Make("app/app.dll", READ_BY_ALL)]);
		string library = Make("root/shared/framework/1.0.0/library.dll", READ_BY_ALL);
		Assert.Empty(SshLinuxPreconditions.Check(options));

		File.SetUnixFileMode(library, READ_BY_ALL | UnixFileMode.OtherWrite);

		Assert.StartsWith($"The file of the runtime '{library}' is not protected", Assert.Single(SshLinuxPreconditions.Check(options)), StringComparison.Ordinal);
	}

	/// <summary>TC-SEPARATION-078: a link in the middle of a chain of links lies in a folder that counts.</summary>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-078")]
	public void StartupPrecondition_LinkThroughAnOpenFolder_IsRefused()
	{
		RootSupport.SkipUnlessRoot();
		string target = Make("target", OWNER_ONLY);
		string middle = Path.Combine("/tmp", "goldbull-ssh-" + Guid.NewGuid().ToString("N"));
		string first = Path.Combine(_folder, "first");

		try
		{
			_ = File.CreateSymbolicLink(middle, target);
			_ = File.CreateSymbolicLink(first, middle);
			SshServerSeparationOptions options = Options();
			options.HostKeyFiles.Add(first);

			Assert.StartsWith("The folder '/tmp' of the host key file", Assert.Single(SshLinuxPreconditions.Check(options)), StringComparison.Ordinal);
		}
		finally
		{
			File.Delete(middle);
		}
	}

	/// <summary>TC-SEPARATION-079: a host key that is no regular file is refused.</summary>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-079")]
	public void StartupPrecondition_HostKeyThatIsAFolder_IsRefused()
	{
		RootSupport.SkipUnlessRoot();
		_ = Make("key/inside", OWNER_ONLY);
		string folder = Path.Combine(_folder, "key");
		File.SetUnixFileMode(folder, OWNER_ONLY);
		SshServerSeparationOptions options = Options();
		options.HostKeyFiles.Add(folder);

		Assert.Equal($"The host key file '{folder}' is not a regular file.", Assert.Single(SshLinuxPreconditions.Check(options)));
	}

	/// <summary>TC-SEPARATION-080: the runtime folder the process is told of has to be there and protected.</summary>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-080")]
	public void StartupPrecondition_RuntimeFolder_HasToBeProtected()
	{
		RootSupport.SkipUnlessRoot();
		SshServerSeparationOptions options = Options();
		_ = Make("runtime/inside", READ_BY_ALL);
		string runtime = Path.Combine(_folder, "runtime");
		Assert.Empty(SshLinuxPreconditions.Check(options, runtime));

		// One that is not there, in a folder where anybody could make it, and a file in the place of the folder.
		string absent = Path.Combine("/tmp", "goldbull-ssh-" + Guid.NewGuid().ToString("N"));
		Assert.Contains("is missing", Assert.Single(SshLinuxPreconditions.Check(options, absent)), StringComparison.Ordinal);
		Assert.Contains("is not protected", Assert.Single(SshLinuxPreconditions.Check(options, Path.Combine(runtime, "inside"))), StringComparison.Ordinal);

		File.SetUnixFileMode(runtime, READ_BY_ALL | UnixFileMode.OtherWrite);
		Assert.Contains($"'{runtime}' is not protected", Assert.Single(SshLinuxPreconditions.Check(options, runtime)), StringComparison.Ordinal);
	}

	/// <summary>TC-SEPARATION-081: the application folder of a linked program is where the link leads.</summary>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-081")]
	public void StartupPrecondition_LinkedProgram_ChecksTheFolderOfItsTarget()
	{
		RootSupport.SkipUnlessRoot();
		string program = Make("installed/program", READ_BY_ALL);
		string library = Make("installed/library.dll", READ_BY_ALL | UnixFileMode.OtherWrite);
		_ = Make("bin/other", READ_BY_ALL);
		string link = Path.Combine(_folder, "bin", "program");
		_ = File.CreateSymbolicLink(link, program);
		SshServerSeparationOptions options = Options();
		options.Command = new SshNetworkCommand(link, []);

		Assert.StartsWith($"The file of the application '{library}'", Assert.Single(SshLinuxPreconditions.Check(options)), StringComparison.Ordinal);
	}

	/// <summary>TC-SEPARATION-073: a failed precondition stops the start of the server.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-073")]
	public async Task StartupPrecondition_Failed_StopsTheStart()
	{
		RootSupport.SkipUnlessRoot();

		OptionsValidationException refused = await Assert.ThrowsAsync<OptionsValidationException>(async () =>
		{
			await using ServerHost host = await ServerHost.StartAsync(
				Token,
				static builder => builder.Services.PostConfigure<SshServerSeparationOptions>(static options =>
				{
					options.Enabled = true;
					options.KeepsIdentity = false;
					options.ServiceAccount = "goldbull-nobody-here";
					options.Command = new SshNetworkCommand(RootSupport.HostPath, []);
				}));
		});

		Assert.Contains("The service account 'goldbull-nobody-here' does not exist.", refused.Failures);
	}

	private static SshServerSeparationOptions Options() => new() { Command = new SshNetworkCommand(RootSupport.HostPath, []) };

	private string Make(string name, UnixFileMode mode)
	{
		string path = Path.Combine(_folder, name);
		_ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, "");
		File.SetUnixFileMode(path, mode);

		return path;
	}
}
