// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests of the platform that the command activities hand to the template engine of a host: a template pack serves it only while a registered device type lists it, so a device type that no driver is registered under (one that was removed,
/// or one that never was) is parsed from a template directory and not from a pack, while a device type of a registered driver, its fallback platforms included, is parsed from the pack. The activities, the parser and the driver registry come from one container.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerCommandActivitiesPackReachabilityTests : IDisposable
{
	private const string ASA = "cisco_asa";
	private const string PACK_COMMAND = "show pack";
	private const string DIRECTORY_COMMAND = "show dir";
	private const string FALLBACK_DEVICE_TYPE = "acme_os";
	private const string FALLBACK_PLATFORM = "acme_base";

	private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("nettiller-activities-templates-");

	/// <summary>Deletes the temporary template directory.</summary>
	public void Dispose() => _directory.Delete(recursive: true);

	private static string Template(string label) => "textextract 1\n\nfield " + label + " `\\S+`\n\nstate Start\n\tmatch `{{" + label + "}}` then emit\n";

	private static string Catalog(string platformPattern, string command, string template) => "catalog 1\nentry `" + platformPattern + "` `" + command + "` uses " + template + "\n";

	private static TemplatePack PackOf(string platformPattern, params IReadOnlyList<string> platforms) =>
		new("activities-pack", platforms, [new TemplateVariant("textextract", 1, new InMemoryTemplateSource(new Dictionary<string, string>
		{
			["index.textextract-catalog"] = Catalog(platformPattern, PACK_COMMAND, "pack_t"),
			["pack_t.textextract"] = Template("pack"),
		}))]);

	private string DirectoryOf(string platformPattern)
	{
		File.WriteAllText(Path.Combine(_directory.FullName, "index.textextract-catalog"), Catalog(platformPattern, DIRECTORY_COMMAND, "dir_t"));
		File.WriteAllText(Path.Combine(_directory.FullName, "dir_t.textextract"), Template("dir"));
		return _directory.FullName;
	}

	private ServiceProvider Host(TemplatePack pack, string directoryPlatformPattern, Action<IDriversBuilder> drivers)
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureDrivers(drivers).UseTextExtractTemplates(
			templates => templates.AddPack("Contoso.Templates", pack),
			options => options.TemplateDirectory = DirectoryOf(directoryPlatformPattern));
		return services.BuildServiceProvider();
	}

	private static NetTillerCommandActivities ActivitiesOf(ServiceProvider provider, string deviceType)
	{
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(new CommandResult { Command = command, Output = "x\n", Prompt = "r1#" }) };
		return TestHarness.Commands(
			client,
			provider.GetRequiredService<ICliOutputParser>(),
			coreOptions: TestHarness.CoreOptions(o => o.DeviceType = deviceType),
			registry: provider.GetRequiredService<DeviceDriverRegistry>());
	}

	private static Task<DeviceCommandResultV2> Parse(NetTillerCommandActivities activities, string command) =>
		activities.SendCommandV2Async(new DeviceCommandRequestV2(command) { Options = DeviceCommandOptions.ParseOutput });

	private static string LabelOf(DeviceCommandResultV2 result)
	{
		Assert.Null(result.ErrorCode);
		return Assert.Single(Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<DeviceParsedRecordV2>>(result.Parsed)).Values.Keys);
	}

	/// <summary>
	/// A device type that no driver is registered under is asked alone, under its own name, and a pack does not serve that name: the template directory still does. A device type of a registered driver is served by the pack. The rows are a
	/// registered <c>cisco_asa</c>, the same device type after its driver was removed, and a device type that was never registered.
	/// </summary>
	/// <param name="deviceType">The device type of the credential domain, which is also the platform of the pack and of the directory.</param>
	/// <param name="removeAsa">Whether the driver <c>cisco_asa</c> is removed.</param>
	/// <param name="packServes">Whether the pack answers the command that only the pack holds.</param>
	[Theory]
	[InlineData(ASA, false, true)]
	[InlineData(ASA, true, false)]
	[InlineData(FALLBACK_DEVICE_TYPE, false, false)]
	public async Task SendCommandV2Async_ParseOutput_ServesAPackOnlyForAPlatformThatARegisteredDriverLists(string deviceType, bool removeAsa, bool packServes)
	{
		// Arrange
		using ServiceProvider provider = Host(PackOf(deviceType, deviceType), deviceType, drivers =>
		{
			if (removeAsa)
			{
				_ = drivers.RemoveDriver(ASA);
			}
		});
		Assert.Equal(deviceType == ASA && !removeAsa, provider.GetRequiredService<DeviceDriverRegistry>().IsSupported(deviceType));
		NetTillerCommandActivities activities = ActivitiesOf(provider, deviceType);

		// Act
		DeviceCommandResultV2 byPack = await Parse(activities, PACK_COMMAND).ConfigureAwait(true);
		DeviceCommandResultV2 byDirectory = await Parse(activities, DIRECTORY_COMMAND).ConfigureAwait(true);

		// Assert
		if (packServes)
		{
			Assert.Equal("pack", LabelOf(byPack));
		}
		else
		{
			Assert.Null(byPack.Parsed);
			Assert.Equal(DeviceErrorCodes.TEMPLATE_NOT_FOUND, byPack.ErrorCode);
		}

		Assert.Equal("dir", LabelOf(byDirectory));
	}

	/// <summary>A device type of a registered driver is asked for its fallback platforms too, and a pack of the fallback platform, which no device type is registered under, answers: the fallback is listed by the driver.</summary>
	[Fact]
	public async Task SendCommandV2Async_ParseOutput_ServesAPackOfAFallbackPlatformOfARegisteredDriver()
	{
		// Arrange
		using ServiceProvider provider = Host(PackOf(FALLBACK_PLATFORM, FALLBACK_PLATFORM), FALLBACK_PLATFORM, static drivers => drivers.AddDriver(FallbackDriver.Platform, static () => new FallbackDriver()));
		Assert.False(provider.GetRequiredService<DeviceDriverRegistry>().IsSupported(FALLBACK_PLATFORM));
		NetTillerCommandActivities activities = ActivitiesOf(provider, FALLBACK_DEVICE_TYPE);

		// Act
		DeviceCommandResultV2 result = await Parse(activities, PACK_COMMAND).ConfigureAwait(true);

		// Assert
		Assert.Equal("pack", LabelOf(result));
	}

	private sealed class FallbackDriver() : DeviceDriver(Platform)
	{
		internal static PlatformDescriptor Platform { get; } = new() { Name = FALLBACK_DEVICE_TYPE, TemplateFallbackPlatforms = [FALLBACK_PLATFORM] };
	}

	private sealed class InMemoryTemplateSource(IReadOnlyDictionary<string, string> files) : ITemplateSource
	{
		public IReadOnlyCollection<string> Names => [.. files.Keys];

		public Stream Open(string name) =>
			files.TryGetValue(name, out string? text) ? new MemoryStream(Encoding.UTF8.GetBytes(text)) : throw new FileNotFoundException("The source holds no resource of that name.", name);
	}
}
