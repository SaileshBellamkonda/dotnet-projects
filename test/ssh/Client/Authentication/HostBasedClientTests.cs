// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

using GoldBull.Ssh.Client.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>What our client sends for the <c>hostbased</c> method (RFC 4252 section 9).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HostBasedClientTests : IDisposable
{
	private const string CLIENT_HOST = "client.example";
	private const string CLIENT_USER = "operator";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public HostBasedClientTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-031")]
	public async Task Request_NamesTheHostAndUser_AndSignsTheSessionIdentifier()
	{
		SignerDouble hostKey = new();
		AuthenticationContextDouble context = new(AuthenticationWire.Success());
		SshHostBasedAuthenticationMethod method = new(hostKey, CLIENT_HOST, CLIENT_USER);

		await method.AuthenticateAsync(context, Token);

		PeerDataReader reader = new(Assert.Single(context.Requests));
		Assert.Equal("ssh-ed25519", reader.ReadText());
		Assert.Equal(hostKey.PublicKey.Blob.ToArray(), reader.ReadString().ToArray());
		Assert.Equal(CLIENT_HOST, reader.ReadText());
		Assert.Equal(CLIENT_USER, reader.ReadText());
		byte[] expected = new PeerDataWriter()
			.WriteString(context.SessionId.Span)
			.WriteByte(AuthenticationWire.REQUEST)
			.WriteString(context.UserName)
			.WriteString(context.ServiceName)
			.WriteString("hostbased")
			.WriteString("ssh-ed25519")
			.WriteString(hostKey.PublicKey.Blob.Span)
			.WriteString(CLIENT_HOST)
			.WriteString(CLIENT_USER)
			.ToArray();
		Assert.Equal(expected, Assert.Single(hostKey.Signed).Data);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-039")]
	public async Task WithoutServerAuthentication_NothingIsSigned()
	{
		SignerDouble hostKey = new();
		AuthenticationContextDouble context = new()
		{
			Protection = SshTransportProtections.Confidentiality | SshTransportProtections.Integrity,
		};
		SshHostBasedAuthenticationMethod method = new(hostKey, CLIENT_HOST, CLIENT_USER);

		await context.RunAsync(method, Token);

		Assert.Equal(SshTransportProtections.ServerAuthentication, method.RequiredProtection);
		Assert.Empty(context.Requests);
		Assert.Empty(hostKey.Signed);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-032")]
	public async Task HostKeyFileThatOthersCanRead_IsRefused()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The file is opened to others through its Unix mode.");
		const string CONTENT = "not-for-other-users";
		ServiceCollection services = new();
		services.AddSsh();
		await using ServiceProvider provider = services.BuildServiceProvider();
		ISshRegistry registry = provider.GetRequiredService<ISshRegistry>();
		string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
		await File.WriteAllTextAsync(path, CONTENT, Token);

		try
		{
			if (!OperatingSystem.IsWindows())
			{
				File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
			}

			ValueTask<ISshPrivateKey> load = SshHostBasedAuthenticationMethod.LoadHostKeyAsync(path, registry, cancellationToken: Token);
			SshKeyException failure = await Assert.ThrowsAsync<SshKeyException>(() => load.AsTask());

			// The content is no key either, so the reason shows that the permissions stopped it before it was read.
			Assert.Equal(SshKeyFailure.UnsafePermissions, failure.Failure);
			Assert.Contains(path, failure.Message, StringComparison.Ordinal);
			Assert.DoesNotContain(CONTENT, failure.ToString(), StringComparison.Ordinal);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-032")]
	[SupportedOSPlatform("windows")]
	public async Task HostKeyFileThatItsListOpensToOthers_IsRefused()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "The file is opened to others through its access list.");
		const string CONTENT = "not-for-other-users";
		ServiceCollection services = new();
		services.AddSsh();
		await using ServiceProvider provider = services.BuildServiceProvider();
		ISshRegistry registry = provider.GetRequiredService<ISshRegistry>();
		FileInfo file = new(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()));
		await File.WriteAllTextAsync(file.FullName, CONTENT, Token);

		try
		{
			FileSecurity security = file.GetAccessControl();
			security.AddAccessRule(new FileSystemAccessRule(
				new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.Read, AccessControlType.Allow));
			file.SetAccessControl(security);

			ValueTask<ISshPrivateKey> load = SshHostBasedAuthenticationMethod.LoadHostKeyAsync(file.FullName, registry, cancellationToken: Token);
			SshKeyException failure = await Assert.ThrowsAsync<SshKeyException>(() => load.AsTask());

			Assert.Equal(SshKeyFailure.UnsafePermissions, failure.Failure);
			Assert.Contains(file.FullName, failure.Message, StringComparison.Ordinal);
			Assert.DoesNotContain(CONTENT, failure.ToString(), StringComparison.Ordinal);
		}
		finally
		{
			File.Delete(file.FullName);
		}
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-033")]
	public async Task SignatureOfTheHostKeySigner_IsSentAsItIs()
	{
		SignerDouble hostKey = new();
		AuthenticationContextDouble context = new(AuthenticationWire.Success());
		SshHostBasedAuthenticationMethod method = new(hostKey, CLIENT_HOST, CLIENT_USER);

		await method.AuthenticateAsync(context, Token);

		PeerDataReader reader = new(Assert.Single(context.Requests));
		reader.ReadString();
		reader.ReadString();
		reader.ReadString();
		reader.ReadString();
		Assert.Equal(Assert.Single(hostKey.Signed).Signature, reader.ReadString().ToArray());
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-032")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public async Task HostKeyFileOfItsOwnerAlone_IsRead()
	{
		ServiceCollection services = new();
		services.AddSsh();
		await using ServiceProvider provider = services.BuildServiceProvider();
		ISshRegistry registry = provider.GetRequiredService<ISshRegistry>();
		using SshEcdsaPrivateKey key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

		try
		{
			await SshPrivateKeyFile.WriteFileAsync(path, key, new SshPrivateKeyWriteOptions { Unencrypted = true }, Token);

			using ISshPrivateKey read = await SshHostBasedAuthenticationMethod.LoadHostKeyAsync(path, registry, cancellationToken: Token);

			Assert.Equal(key.PublicKey.Blob.ToArray(), read.PublicKey.Blob.ToArray());
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-032")]
	public async Task HostKeyFileThatIsNotThere_FailsWithItsPath()
	{
		ServiceCollection services = new();
		services.AddSsh();
		await using ServiceProvider provider = services.BuildServiceProvider();
		string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

		SshKeyException failure = await Assert.ThrowsAsync<SshKeyException>(() =>
			SshHostBasedAuthenticationMethod.LoadHostKeyAsync(path, provider.GetRequiredService<ISshRegistry>(), cancellationToken: Token).AsTask());

		Assert.Contains(path, failure.Message, StringComparison.Ordinal);
	}

	public void Dispose() => _timeout.Dispose();
}
