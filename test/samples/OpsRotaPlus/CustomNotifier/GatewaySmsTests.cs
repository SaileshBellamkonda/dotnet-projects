// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.CustomNotifier;

/// <summary>What an adapter promises: an id when accepted, <see langword="null"/> when refused, and a failure otherwise.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GatewaySmsTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task AnAcceptedMessage_AnswersTheIdOfTheGateway_AndArrivesAsSent()
	{
		await using StandInGateway gateway = await StandInGateway.StartAsync(Token);
		await using ServiceProvider services = Services(gateway.Address, gateway.ApiKey);

		string? id = await Sms(services).SendSmsAsync("+15555550100", "Disk full.", Token);

		Assert.False(string.IsNullOrEmpty(id));
		Assert.Equal([new GatewayMessage("+15555550100", "Disk full.")], gateway.Received);
	}

	[Fact]
	public async Task ARefusedMessage_AnswersNull()
	{
		await using StandInGateway gateway = await StandInGateway.StartAsync(Token);
		await using ServiceProvider services = Services(gateway.Address, gateway.ApiKey);

		Assert.Null(await Sms(services).SendSmsAsync("+000555550100", "Disk full.", Token));
		Assert.Empty(gateway.Received);
	}

	[Fact]
	public async Task AWrongKey_Throws_AndTheFailureShowsNeitherTheKeyNorTheNumber()
	{
		await using StandInGateway gateway = await StandInGateway.StartAsync(Token);
		await using ServiceProvider services = Services(gateway.Address, "not-the-key-of-the-gateway");

		HttpRequestException exception = await Assert.ThrowsAsync<HttpRequestException>(
			() => Sms(services).SendSmsAsync("+15555550100", "Disk full.", Token));

		Assert.DoesNotContain("not-the-key-of-the-gateway", exception.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("+15555550100", exception.ToString(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("http://sms.example.invalid", "a-key", "BaseAddress")]
	[InlineData("https://sms.example.invalid", "", "ApiKey")]
	public async Task OptionsThatCannotWork_FailBeforeAnythingIsSent(string address, string apiKey, string named)
	{
		await using ServiceProvider services = Services(new Uri(address), apiKey);

		OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(
			() => Sms(services).SendSmsAsync("+15555550100", "Disk full.", Token));

		Assert.Contains(named, exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ASecondAdapter_IsReachedByItsKey()
	{
		await using StandInGateway first = await StandInGateway.StartAsync(Token);
		await using StandInGateway second = await StandInGateway.StartAsync(Token);
		ServiceCollection registrations = new();
		registrations.AddGatewaySms(options => (options.BaseAddress, options.ApiKey) = (first.Address, first.ApiKey));
		registrations.AddGatewaySms(options => (options.BaseAddress, options.ApiKey) = (second.Address, second.ApiKey), "second");
		await using ServiceProvider services = registrations.BuildServiceProvider();

		await services.GetRequiredKeyedService<IOpsRotaPlusSmsNotificationService>("second").SendSmsAsync("+15555550100", "Disk full.", Token);

		Assert.Empty(first.Received);
		Assert.Single(second.Received);
	}

	[Fact]
	public async Task TheSample_ShowsOneAcceptedAndOneRefusedMessage()
	{
		using StringWriter output = new(CultureInfo.InvariantCulture);

		await Program.RunAsync(output, Token);

		Assert.Contains("+15555550100: accepted as", output.ToString(), StringComparison.Ordinal);
		Assert.Contains("+000555550100: the gateway did not accept it.", output.ToString(), StringComparison.Ordinal);
	}

	private static ServiceProvider Services(Uri address, string apiKey)
	{
		ServiceCollection services = new();
		services.AddGatewaySms(options => (options.BaseAddress, options.ApiKey) = (address, apiKey));
		return services.BuildServiceProvider();
	}

	private static IOpsRotaPlusSmsNotificationService Sms(ServiceProvider services)
		=> services.GetRequiredService<IOpsRotaPlusSmsNotificationService>();
}
