// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>Host keys that the server reads from files are the files a separated server checks before it starts.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HostKeyFileTests : IDisposable
{
	private const string OWNER = "host-key-tests";

	private readonly string _folder = Directory.CreateTempSubdirectory("ssh-host-key").FullName;

	private string KeyPath => Path.Combine(_folder, "host.pem");

	public void Dispose() => Directory.Delete(_folder, recursive: true);

	[Theory]
	[InlineData("")]
	[InlineData("a passphrase")]
	[Trait("Case", "TC-SEPARATION-110")]
	public async Task HostKeyOfAFile_IsTheHostKeyAndItsFileIsKept(string passphrase)
	{
		ArgumentNullException.ThrowIfNull(passphrase);
		ServiceCollection services = new();
		byte[] blob = Write(services, passphrase);
		services.AddSshServer("one").AddHostKeyFile(OWNER, "key", KeyPath, passphrase.AsMemory());
		await using ServiceProvider provider = services.BuildServiceProvider();

		SshServerSeparationOptions separation = provider.GetRequiredService<IOptionsMonitor<SshServerSeparationOptions>>().Get("one");
		ISshSigner signer = Assert.Single(
			provider.GetRequiredService<SshServerSetup>().Items<ISshSigner>(provider, "one", SshServerHandlerFeatureSeams.HOST_KEY)).Item;

		Assert.Equal(KeyPath, Assert.Single(separation.AddedKeyFiles));
		Assert.Equal(blob, signer.PublicKey.Blob.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-111")]
	public async Task HostKeyFileThatIsNotThere_IsNamed()
	{
		ServiceCollection services = new();
		services.AddSshServer("one").AddHostKeyFile(OWNER, "key", KeyPath);
		await using ServiceProvider provider = services.BuildServiceProvider();

		SshKeyException failure = Assert.Throws<SshKeyException>(
			() => provider.GetRequiredService<SshServerSetup>().Items<ISshSigner>(provider, "one", SshServerHandlerFeatureSeams.HOST_KEY));

		Assert.Contains(KeyPath, failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-112")]
	public async Task HostKeyFileThatOthersCanRead_FailsTheStartCheck()
	{
		if (!OperatingSystem.IsLinux())
		{
			Assert.Skip("A separated server runs on Linux only.");

			return;
		}

		ServiceCollection services = new();
		_ = Write(services, "");
		File.SetUnixFileMode(KeyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
		services.AddSshServer("one").AddHostKeyFile(OWNER, "key", KeyPath);
		await using ServiceProvider provider = services.BuildServiceProvider();
		SshServerSeparationOptions separation = provider.GetRequiredService<IOptionsMonitor<SshServerSeparationOptions>>().Get("one");

		Assert.Contains(SshLinuxPreconditions.Check(separation), failure => failure.Contains(KeyPath, StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-113")]
	public async Task SecondFileUnderOneName_LeavesTheFirstChecked()
	{
		if (!OperatingSystem.IsLinux())
		{
			Assert.Skip("A separated server runs on Linux only.");

			return;
		}

		ServiceCollection services = new();
		byte[] blob = Write(services, "");
		File.SetUnixFileMode(KeyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
		string other = Path.Combine(_folder, "other.pem");
		ISshServerBuilder builder = services.AddSshServer("one");
		builder.AddHostKeyFile(OWNER, "key", KeyPath);
		builder.AddHostKeyFile(OWNER, "key", other);
		await using ServiceProvider provider = services.BuildServiceProvider();
		SshServerSeparationOptions separation = provider.GetRequiredService<IOptionsMonitor<SshServerSeparationOptions>>().Get("one");

		ISshSigner signer = Assert.Single(
			provider.GetRequiredService<SshServerSetup>().Items<ISshSigner>(provider, "one", SshServerHandlerFeatureSeams.HOST_KEY)).Item;

		Assert.Equal(blob, signer.PublicKey.Blob.ToArray());
		Assert.Contains(SshLinuxPreconditions.Check(separation), failure => failure.Contains(KeyPath, StringComparison.Ordinal));
	}

	// Writes a new key to the file and gives its public part.
	private byte[] Write(ServiceCollection services, string passphrase)
	{
		services.AddSsh();
		using ServiceProvider provider = services.BuildServiceProvider();
		ISshRegistry registry = provider.GetRequiredService<ISshRegistry>();
		using ECDsa made = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using ISshPrivateKey key = SshPrivateKeyFile.Parse(made.ExportPkcs8PrivateKeyPem(), registry);
		File.WriteAllText(
			KeyPath,
			SshPrivateKeyFile.Write(
				key,
				new SshPrivateKeyWriteOptions { Passphrase = passphrase.AsMemory(), Unencrypted = passphrase.Length == 0 }));

		return key.PublicKey.Blob.ToArray();
	}
}
