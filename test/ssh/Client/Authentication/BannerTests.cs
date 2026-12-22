// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>The banners a server shows before authentication is complete (RFC 4252 section 5.4).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class BannerTests : IDisposable
{
	private const int MAXIMUM_LENGTH = 4096;
	private const int MAXIMUM_BANNERS = 10;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly BannerHandlerDouble _handler = new();

	public BannerTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-AUTHCLIENT-034")]
	public async Task Banner_IsDelivered_UnlessTurnedOff(bool deliver)
	{
		await using TestServer server = new();
		await using TestClient client = NewClient(server, deliver);
		Task<SshConnection> serving = server.AcceptAsync(
			static _ => [SshAuthenticationMessages.Banner("Authorized use only."), SshAuthenticationMessages.Success()],
			Token);

		await using ISshConnection connection = await client.ConnectAsync(Identity(server), Token);
		await serving;

		Assert.Equal(deliver ? ["Authorized use only."] : [], _handler.Banners.Select(static banner => banner.Message));
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-035")]
	public async Task BannerWithControlCharacters_ArrivesEscaped_WithItsLines()
	{
		await using TestServer server = new();
		await using TestClient client = NewClient(server);
		Task<SshConnection> serving = server.AcceptAsync(
			static _ => [SshAuthenticationMessages.Banner("\u001b[2Jfirst\r\nsecond\u0007"), SshAuthenticationMessages.Success()],
			Token);

		await using ISshConnection connection = await client.ConnectAsync(Identity(server), Token);
		await serving;

		string message = Assert.Single(_handler.Banners).Message;
		Assert.DoesNotContain('\u001b', message);
		Assert.DoesNotContain('\u0007', message);
		string[] lines = message.ReplaceLineEndings("\n").Split('\n');
		Assert.Equal(2, lines.Length);
		Assert.Contains("first", lines[0], StringComparison.Ordinal);
		Assert.Contains("second", lines[1], StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(1, 4 * MAXIMUM_LENGTH)]
	[InlineData(100, 16)]
	[Trait("Case", "TC-AUTHCLIENT-035")]
	public async Task BannersBeyondTheLimits_EndTheConnection(int count, int length)
	{
		await using TestServer server = new();
		await using TestClient client = NewClient(server);
		SshMessage banner = default;
		Task<SshConnection> serving = server.AcceptAsync(
			_ =>
			{
				banner = SshAuthenticationMessages.Banner(new string('a', length));

				return [.. Enumerable.Repeat(banner, count), SshAuthenticationMessages.Success()];
			},
			Token);

		await Assert.ThrowsAnyAsync<SshException>(() => client.ConnectAsync(Identity(server), Token));

		Assert.True(_handler.Banners.Count <= MAXIMUM_BANNERS);
		Assert.All(_handler.Banners, static shown => Assert.True(shown.Message.Length <= MAXIMUM_LENGTH));
	}

	public void Dispose() => _timeout.Dispose();

	private static SshConnectionIdentity Identity(TestServer server) => TestClient.Identity(server, new PasswordMethod(TestServer.PASSWORD));

	private TestClient NewClient(TestServer server, bool deliver = true) => new(
		server.Connector,
		builder => builder
			.UseBannerHandler(TestClient.OWNER, _handler)
			.UpdateAuthenticationOptions(TestClient.OWNER, options =>
			{
				options.DeliverBanners = deliver;
				options.MaximumBannerLength = MAXIMUM_LENGTH;
				options.MaximumBanners = MAXIMUM_BANNERS;
			}));
}
