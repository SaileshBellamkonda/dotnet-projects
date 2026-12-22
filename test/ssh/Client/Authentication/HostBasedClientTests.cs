// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>What our client sends for the <c>hostbased</c> method (RFC 4252 section 9).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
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

			Assert.Contains(path, failure.Message, StringComparison.Ordinal);
			Assert.DoesNotContain(CONTENT, failure.ToString(), StringComparison.Ordinal);
		}
		finally
		{
			File.Delete(path);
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

	public void Dispose() => _timeout.Dispose();
}
