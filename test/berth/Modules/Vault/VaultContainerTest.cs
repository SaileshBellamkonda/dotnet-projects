// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Vault;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit runs public test classes only.")]
public abstract class VaultContainerTest : IAsyncLifetime
{
	private readonly VaultContainer _vaultContainer;

	private readonly string _rootToken;

	private VaultContainerTest(VaultContainer vaultContainer, string rootToken)
	{
		_vaultContainer = vaultContainer;
		_rootToken = rootToken;
	}

	public async ValueTask InitializeAsync()
	{
		await _vaultContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ReadSecretReturnsWrittenSecret()
	{
		// Given
		const string helloWorld = "Hello, World!";

		string path = Guid.NewGuid().ToString("D");

		TokenAuthMethodInfo authMethod = new TokenAuthMethodInfo(_rootToken);

		VaultClient vaultClient = new VaultClient(new VaultClientSettings(_vaultContainer.GetBaseAddress(), authMethod));

		// When
		_ = await vaultClient.V1.Secrets.KeyValue.V2.WriteSecretAsync(path, new Dictionary<string, object> { { "message", helloWorld } }, mountPoint: "secret")
			.ConfigureAwait(true);

		Secret<SecretData> secret = await vaultClient.V1.Secrets.KeyValue.V2.ReadSecretAsync(path, mountPoint: "secret")
			.ConfigureAwait(true);

		// Then
		Assert.Equal(helloWorld, secret.Data.Data["message"].ToString());
		Assert.Equal(_vaultContainer.GetBaseAddress(), _vaultContainer.GetConnectionString());
	}

	protected virtual ValueTask DisposeAsyncCore()
	{
		return _vaultContainer.DisposeAsync();
	}

	[UsedImplicitly]
	public sealed class VaultDefaultConfiguration : VaultContainerTest
	{
		public VaultDefaultConfiguration()
			: base(new VaultBuilder(TestSession.GetImageFromDockerfile()).Build(), VaultBuilder.DefaultRootToken)
		{
		}
	}

	[UsedImplicitly]
	public sealed class VaultInitCommandConfiguration : VaultContainerTest
	{
		private static readonly string RootToken = Guid.NewGuid().ToString("D");

		public VaultInitCommandConfiguration()
			: base(new VaultBuilder(TestSession.GetImageFromDockerfile()).WithRootToken(RootToken).WithInitCommand("secrets enable transit", "write -f transit/keys/orders").Build(), RootToken)
		{
		}

		[Fact]
		[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
		public async Task ReadEncryptionKeyReturnsCreatedKey()
		{
			// Given
			TokenAuthMethodInfo authMethod = new TokenAuthMethodInfo(_rootToken);

			VaultClient vaultClient = new VaultClient(new VaultClientSettings(_vaultContainer.GetBaseAddress(), authMethod));

			// When
			Secret<EncryptionKeyInfo> encryptionKey = await vaultClient.V1.Secrets.Transit.ReadEncryptionKeyAsync("orders")
				.ConfigureAwait(true);

			// Then
			Assert.Equal("orders", encryptionKey.Data.Name);
		}
	}
}
