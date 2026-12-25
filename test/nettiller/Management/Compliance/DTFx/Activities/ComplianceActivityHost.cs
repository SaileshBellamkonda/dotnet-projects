// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

/// <summary>
/// A worker host with the compliance activities for two credential domains, the default one and <see cref="BRANCH"/>. Each
/// domain has its own user, password, scripted devices, Git archive, rule pack and sink, so that a test can tell which
/// domain did what. Both domains read the same inventory sources.
/// </summary>
internal sealed class ComplianceActivityHost : IAsyncDisposable
{
	/// <summary>The second credential domain, which is also the service key of its registration.</summary>
	internal const string BRANCH = "branch";

	/// <summary>The name of the inventory source most tests use.</summary>
	internal const string SOURCE = "lab";

	/// <summary>The user of the default domain.</summary>
	internal const string DEFAULT_USER = "default-reader";

	/// <summary>The user of the branch domain.</summary>
	internal const string BRANCH_USER = "branch-reader";

	/// <summary>The password of the default domain.</summary>
	internal const string DEFAULT_PASSWORD = "Default-Pass-1";

	/// <summary>The password of the branch domain.</summary>
	internal const string BRANCH_PASSWORD = "Branch-Pass-2";

	private const string OWNER = "GoldBull.NetTiller.Management.Compliance.Workflow.Steps.Tests";

	private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("nt-compliance-");

	private readonly ServiceProvider _provider;

	/// <summary>Builds the host.</summary>
	/// <param name="sources">The inventory sources.</param>
	/// <param name="services">Registrations that a test adds of its own.</param>
	/// <param name="archive">Whether the domains register an archive store.</param>
	/// <param name="pack">The rule pack of both domains.</param>
	/// <param name="defaultOptions">What the host allows the activities of the default domain; the branch domain keeps the defaults.</param>
	internal ComplianceActivityHost(
		IEnumerable<ListInventorySource> sources,
		Action<IServiceCollection>? services = null,
		bool archive = true,
		string pack = SampleConfiguration.PACK_JSON,
		Action<ComplianceActivityOptions>? defaultOptions = null)
	{
		DefaultFleet = new ScriptedFleet(Time);
		BranchFleet = new ScriptedFleet(Time);

		ServiceCollection collection = new();
		_ = collection.AddSingleton<TimeProvider>(Time);

		INetTillerBuilder defaultDomain = AddDomains(collection, DefaultFleet, BranchFleet, archive ? _directory : null, pack);
		foreach (ListInventorySource source in sources)
		{
			_ = defaultDomain.ConfigureState(state => state.AddInventorySource(source));
		}

		services?.Invoke(collection);
		_ = collection.AddDurableTaskWorker(worker => worker
			.AddNetTillerManagementComplianceActivities(configure: defaultOptions)
			.AddNetTillerManagementComplianceActivities(BRANCH));
		_provider = collection.BuildServiceProvider();
	}

	/// <summary>Gets the clock of the host, which the test moves.</summary>
	internal ManualTimeProvider Time { get; } = new();

	/// <summary>Gets the devices that the default domain reaches.</summary>
	internal ScriptedFleet DefaultFleet { get; }

	/// <summary>Gets the devices that the branch domain reaches.</summary>
	internal ScriptedFleet BranchFleet { get; }

	/// <summary>Gets the container.</summary>
	internal IServiceProvider Services => _provider;

	/// <summary>Gets an inventory entry of a Cisco IOS device whose host is its name.</summary>
	internal static DeviceInventoryEntry Entry(string name, string? domain = null, bool keyed = true, params (string Name, string Value)[] attributes) => new()
	{
		Name = name,
		Host = HostOf(name),
		DeviceType = "cisco_ios",
		CredentialDomain = domain,
		DeviceKey = keyed ? "cmdb-" + name : null,
		Attributes = attributes.ToDictionary(static attribute => attribute.Name, static attribute => attribute.Value, StringComparer.OrdinalIgnoreCase),
	};

	/// <summary>Gets the host of the entry of a name.</summary>
	internal static string HostOf(string name) => name + ".example.com";

	/// <summary>Gets the activities of a domain; <see langword="null"/> for the default one.</summary>
	internal IComplianceActivities Activities(string? domain = null) => _provider.GetRequiredKeyedService<IComplianceActivities>(domain);

	/// <summary>Gets the archive store of a domain.</summary>
	internal IConfigArchiveStore Archive(string? domain = null) => _provider.GetRequiredKeyedService<IConfigArchiveStore>(domain);

	/// <summary>Gets the sink of a domain.</summary>
	internal RecordingComplianceSink Sink(string? domain = null) =>
		Assert.Single(_provider.GetKeyedServices<IComplianceScanSink>(domain).OfType<RecordingComplianceSink>());

	/// <summary>Runs an activity that has to fail, and gives the failure and the code its reason carries.</summary>
	internal static async Task<(DurableTaskFailureException Failure, string Code)> FailureOfAsync(Func<Task> action)
	{
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(action).ConfigureAwait(true);
		Assert.True(NetTillerFailure.TryParseReason(failure.Message, out string? code), $"The reason has no code: {failure.Message}");
		return (failure, code);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _provider.DisposeAsync().ConfigureAwait(false);
		DeleteArchives(_directory);
	}

	/// <summary>Registers the two domains, and gives the builder of the default one.</summary>
	/// <param name="services">The services of the host.</param>
	/// <param name="defaultFleet">The devices of the default domain.</param>
	/// <param name="branchFleet">The devices of the branch domain.</param>
	/// <param name="archives">Where the Git archives go, or <see langword="null"/> to register none.</param>
	/// <param name="pack">The rule pack of both domains.</param>
	/// <returns>The builder of the default domain.</returns>
	internal static INetTillerBuilder AddDomains(IServiceCollection services, ScriptedFleet defaultFleet, ScriptedFleet branchFleet, DirectoryInfo? archives, string pack)
	{
		INetTillerBuilder defaultDomain = Domain(services, null, DEFAULT_USER, DEFAULT_PASSWORD, defaultFleet, archives, pack);
		_ = Domain(services, BRANCH, BRANCH_USER, BRANCH_PASSWORD, branchFleet, archives, pack);
		return defaultDomain;
	}

	/// <summary>Deletes the directory of the archives.</summary>
	/// <param name="archives">The directory.</param>
	internal static void DeleteArchives(DirectoryInfo archives)
	{
		// Git marks its objects read-only, and Windows does not delete a read-only file.
		foreach (FileInfo file in archives.EnumerateFiles("*", SearchOption.AllDirectories))
		{
			file.Attributes = FileAttributes.Normal;
		}

		archives.Delete(recursive: true);
	}

	private static INetTillerBuilder Domain(IServiceCollection services, string? key, string user, string password, ScriptedFleet fleet, DirectoryInfo? archives, string pack)
	{
		INetTillerBuilder netTiller = services
			.AddNetTiller(
				options =>
				{
					options.Username = user;
					options.Password = password;
					if (key == BRANCH)
					{
						options.SecretLinePatterns.Add("^branch-token .*");
					}
				},
				key)
			.UseCustomProtocol(OWNER, FakeDeviceProtocol.Descriptor, fleet)
			.ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver());

		if (archives is not null)
		{
			_ = netTiller.UseGitArchive(Path.Combine(archives.FullName, key ?? "default"));
		}

		using MemoryStream stream = new(Encoding.UTF8.GetBytes(pack));
		return netTiller.AddComplianceRulePack(stream).AddComplianceScanSink<RecordingComplianceSink>();
	}
}
