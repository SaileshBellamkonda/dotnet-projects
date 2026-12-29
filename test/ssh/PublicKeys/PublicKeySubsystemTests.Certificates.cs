// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.PublicKeys.Doubles;

namespace GoldBull.Ssh.PublicKeys;

public sealed partial class PublicKeySubsystemTests
{
	private const string FORMAT = "test-certificate@example.test";

	[Fact]
	[Trait("Case", "TC-PKSUB-019")]
	public async Task Certificate_IsAddedListedAndRemoved()
	{
		await using PublicKeyHost host = await CertificateHostAsync(new AccessPolicy());
		SshPublicKeyClient client = await host.OpenClientAsync(Token, version: 3);
		SshPublicKeyCertificate certificate = Certificate();

		await client.AddCertificateAsync(certificate, cancellationToken: Token);
		SshPublicKeyCertificate listed = Assert.Single(await client.ListCertificatesAsync(Token));
		await client.RemoveCertificateAsync(certificate, Token);

		Assert.Equal(certificate.Blob.ToArray(), listed.Blob.ToArray());
		Assert.Equal(FORMAT, listed.Format);
		Assert.Equal(SshPublicKeySubsystemNames.DEFAULT_NAMESPACE, listed.Namespace);
		Assert.Empty(await client.ListCertificatesAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-020")]
	public async Task CertificateWithoutPermission_IsNotAuthorized()
	{
		await using PublicKeyHost host = await CertificateHostAsync(new AccessPolicy(manage: false));
		SshPublicKeyCertificate stored = Certificate();
		await host.Certificates.AddAsync("alice", stored, Token);
		SshPublicKeyClient client = await host.OpenClientAsync(Token, version: 3);

		await AssertStatusAsync(SshPublicKeyStatus.ActionNotAuthorized, client.AddCertificateAsync(Certificate(2), cancellationToken: Token));
		await AssertStatusAsync(SshPublicKeyStatus.ActionNotAuthorized, client.RemoveCertificateAsync(stored, Token));

		Assert.Same(stored, Assert.Single(host.Certificates.Of("alice")));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-021")]
	public async Task NamespaceThatMayNotBeCreated_IsRefused()
	{
		await using PublicKeyHost host = await CertificateHostAsync(new AccessPolicy(create: false));
		SshPublicKeyClient client = await host.OpenClientAsync(Token, version: 3);

		await AssertStatusAsync(
			SshPublicKeyStatus.CannotCreateNamespace,
			client.AddCertificateAsync(Certificate(certificateNamespace: "new"), cancellationToken: Token));

		Assert.Empty(host.Certificates.Of("alice"));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(2)]
	[Trait("Case", "TC-PKSUB-022")]
	public async Task MissingOrRepeatedNamespace_IsAFailure(int namespaces)
	{
		await using PublicKeyHost host = await CertificateHostAsync(new AccessPolicy());
		SubsystemWire wire = await host.OpenWireAsync(await host.ConnectAsync(Token), Token, SshPublicKeySubsystemNames.PUBLICKEY_P6R);
		await wire.ExchangeVersionsAsync(3, Token);

		// The add-certificate request of RFC 7076 section 4.1.
		await wire.SendAsync("add-certificate", Token, fields =>
		{
			fields.WriteString(FORMAT).WriteString([1, 2, 3]).WriteBoolean(false).WriteUInt32((uint)namespaces);

			for (int index = 0; index < namespaces; index++)
			{
				fields.WriteString("namespace").WriteString(SshPublicKeySubsystemNames.DEFAULT_NAMESPACE).WriteBoolean(true);
			}
		});

		Assert.Equal(SshPublicKeyStatus.GeneralFailure, await wire.ReadStatusAsync(Token));
		Assert.Empty(host.Certificates.Of("alice"));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-023")]
	public async Task CertificateFailures_HaveTheirOwnCodes()
	{
		await using PublicKeyHost host = await CertificateHostAsync(new AccessPolicy());
		SshPublicKeyCertificate stored = Certificate();
		await host.Certificates.AddAsync("alice", stored, Token);
		SshPublicKeyClient client = await host.OpenClientAsync(Token, version: 3);

		await AssertStatusAsync(SshPublicKeyStatus.CertificateNotFound, client.RemoveCertificateAsync(Certificate(2), Token));
		await AssertStatusAsync(SshPublicKeyStatus.CertificateAlreadyPresent, client.AddCertificateAsync(stored, cancellationToken: Token));
		await AssertStatusAsync(
			SshPublicKeyStatus.CertificateNotSupported,
			client.AddCertificateAsync(new SshPublicKeyCertificate { Format = "other@example.test", Blob = new byte[] { 1 } }, cancellationToken: Token));
	}

	[Theory]
	[InlineData(300, true)]
	[InlineData(301, false)]
	[Trait("Case", "TC-PKSUB-024")]
	public async Task NamespaceName_HasAtMost300Characters(int length, bool accepted)
	{
		await using PublicKeyHost host = await CertificateHostAsync(new AccessPolicy(create: true));
		SshPublicKeyClient client = await host.OpenClientAsync(Token, version: 3);
		Task adding = client.AddCertificateAsync(Certificate(certificateNamespace: new string('n', length)), cancellationToken: Token);

		if (accepted)
		{
			await adding;
		}
		else
		{
			await AssertStatusAsync(SshPublicKeyStatus.GeneralFailure, adding);
		}

		Assert.Equal(accepted ? 1 : 0, host.Certificates.Of("alice").Count);
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-025")]
	public async Task UnknownCriticalAttribute_FailsRemoveAndList()
	{
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		SshPublicKey key = TestKeys.Make();
		host.Keys.Seed("alice", key);
		SshPublicKeyClient client = await host.OpenClientAsync(Token, version: 3);
		SshAuthorizedKeyOption[] unknown = [new("frobnicate@example.test", string.Empty, true)];

		await AssertStatusAsync(SshPublicKeyStatus.AttributeNotSupported, client.RemoveAsync(key, unknown, Token));
		await AssertStatusAsync(SshPublicKeyStatus.AttributeNotSupported, client.ListAsync(unknown, Token));

		Assert.Single(host.Keys.Of("alice"));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-026")]
	public async Task StorageLimit_RefusesTheNextKey()
	{
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token, new PublicKeyHostSettings { Subsystem = options => options.MaximumKeysPerUser = 2 });
		host.Keys.Seed("alice", TestKeys.Make());
		host.Keys.Seed("alice", TestKeys.Make());
		SshPublicKeyClient client = await host.OpenClientAsync(Token);

		await AssertStatusAsync(SshPublicKeyStatus.StorageExceeded, client.AddAsync(new SshAuthorizedKey { Key = TestKeys.Make() }, cancellationToken: Token));

		Assert.Equal(2, host.Keys.Of("alice").Count);
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-027")]
	public async Task PacketLongerThanTheLimit_ClosesTheChannelBeforeItsBody()
	{
		const int LIMIT = 262144;
		const string NAME = "frobnicate";
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		ISshConnection connection = await host.ConnectAsync(Token);
		SubsystemWire first = await host.OpenWireAsync(connection, Token);
		await first.ExchangeVersionsAsync(2, Token);

		// The name takes its own length and four bytes of the packet.
		await first.SendAsync(NAME, Token, fields => fields.WriteRaw(new byte[LIMIT - NAME.Length - 4]));

		Assert.Equal(SshPublicKeyStatus.RequestNotSupported, await first.ReadStatusAsync(Token));
		SubsystemWire second = await host.OpenWireAsync(connection, Token);
		await second.ExchangeVersionsAsync(2, Token);

		// Only the length is sent, so the channel cannot close for anything but the length.
		await second.SendBytesAsync(new PeerDataWriter().WriteUInt32(LIMIT + 1).ToArray(), Token);

		Assert.Null(await second.ReadAsync(Token));
		await first.SendAsync("list", Token);
		Assert.Equal(SshPublicKeyStatus.Success, await first.ReadStatusAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-028")]
	public async Task AttributeCountBeyondTheAttributes_IsAFailure()
	{
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		SubsystemWire wire = await host.OpenWireAsync(await host.ConnectAsync(Token), Token);
		await wire.ExchangeVersionsAsync(2, Token);
		SshPublicKey key = TestKeys.Make();

		// The add request of RFC 4819 section 4.1, with three attributes announced and one sent.
		await wire.SendAsync("add", Token, fields => fields
			.WriteString(key.KeyType)
			.WriteString(key.Blob.Span)
			.WriteBoolean(false)
			.WriteUInt32(3)
			.WriteString("comment")
			.WriteString("laptop")
			.WriteBoolean(false));

		Assert.Equal(SshPublicKeyStatus.GeneralFailure, await wire.ReadStatusAsync(Token));
		Assert.Empty(host.Keys.Of("alice"));
	}

	private static SshPublicKeyCertificate Certificate(byte content = 1, string certificateNamespace = SshPublicKeySubsystemNames.DEFAULT_NAMESPACE) =>
		new() { Format = FORMAT, Blob = new byte[] { content, content, content }, Namespace = certificateNamespace };

	private Task<PublicKeyHost> CertificateHostAsync(AccessPolicy policy) => PublicKeyHost.StartAsync(Token, new PublicKeyHostSettings
	{
		Subsystem = options =>
		{
			options.AccessPolicy = policy;
			options.CertificateFormats.Add(FORMAT);
		},
	});
}
