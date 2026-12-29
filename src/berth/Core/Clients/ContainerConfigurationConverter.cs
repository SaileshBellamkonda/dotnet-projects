// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Clients;

internal sealed class ContainerConfigurationConverter(IContainerConfiguration configuration, bool includeEngineResources = true)
{
	private const string UDP_PROTOCOL_SUFFIX = "/udp";

	private const string TCP_PROTOCOL_SUFFIX = "/tcp";

	private const string SCTP_PROTOCOL_SUFFIX = "/sctp";

	private static readonly string[] _protocols = [UDP_PROTOCOL_SUFFIX, TCP_PROTOCOL_SUFFIX, SCTP_PROTOCOL_SUFFIX];

	public IList<string>? Entrypoint { get; } = new ToCollection().Convert(configuration.Entrypoint)?.ToList();

	public IList<string>? Command { get; } = new ToCollection().Convert(configuration.Command)?.ToList();

	public IList<string>? ExtraHosts { get; } = new ToCollection().Convert(configuration.ExtraHosts)?.ToList();

	public IList<string>? Environments { get; } = new ToMappedList().Convert(configuration.Environments)?.ToList();

	public IDictionary<string, string>? Labels { get; } = new ToDictionary().Convert(configuration.Labels)?.ToDictionary(item => item.Key, item => item.Value);

	public IDictionary<string, EmptyStruct>? ExposedPorts { get; } = new ToExposedPorts().Convert(configuration.ExposedPorts)?.ToDictionary(item => item.Key, item => item.Value);

	public IDictionary<string, IList<PortBinding>>? PortBindings { get; } = new ToPortBindings().Convert(configuration.PortBindings)?.ToDictionary(item => item.Key, item => item.Value);

	public IList<Mount>? Mounts { get; } = new ToMounts().Convert(includeEngineResources ? configuration.Mounts : [])?.ToList();

	public IDictionary<string, EndpointSettings>? Networks { get; } = new ToNetworks(configuration).Convert(includeEngineResources ? configuration.Networks : [])?.ToDictionary(item => item.Key, item => item.Value);

	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The engine names a port protocol in lower case.")]
	public static string GetQualifiedPort(string containerPort) => Array.Exists(_protocols, portSuffix => containerPort.EndsWith(portSuffix, StringComparison.OrdinalIgnoreCase))
			? containerPort.ToLowerInvariant() : containerPort + TCP_PROTOCOL_SUFFIX;

	private sealed class ToCollection : CollectionConverter<string, string>
	{
		public ToCollection()
			: base(nameof(ToCollection))
		{
		}

		public override IEnumerable<string>? Convert([CanBeNull] IEnumerable<string>? source) => source;
	}

	private sealed class ToMounts : CollectionConverter<IMount, Mount>
	{
		public ToMounts()
			: base(nameof(ToMounts))
		{
		}

		public override IEnumerable<Mount>? Convert([CanBeNull] IEnumerable<IMount>? source) => source?.Select(mount =>
																										 {
																											 bool readOnly = AccessMode.ReadOnly.Equals(mount.AccessMode);
																											 return new Mount { Type = mount.Type.Type, Source = mount.Source, Target = mount.Target, ReadOnly = readOnly };
																										 });
	}

	private sealed class ToNetworks(IContainerConfiguration configuration) : CollectionConverter<INetwork, KeyValuePair<string, EndpointSettings>>(nameof(ToNetworks))
	{
		private readonly IContainerConfiguration _configuration = configuration;

		public override IEnumerable<KeyValuePair<string, EndpointSettings>>? Convert([CanBeNull] IEnumerable<INetwork>? source)
		{
			var endpointSettings = new EndpointSettings { Aliases = _configuration.NetworkAliases?.ToList(), MacAddress = _configuration.MacAddress };
			return source?.Select(network => new KeyValuePair<string, EndpointSettings>(network.Name, endpointSettings));
		}
	}

	private sealed class ToMappedList : DictionaryConverter<IEnumerable<string>>
	{
		public ToMappedList()
			: base(nameof(ToMappedList))
		{
		}

		public override IEnumerable<string>? Convert([CanBeNull] IEnumerable<KeyValuePair<string, string>>? source) => source?.Select(item => string.Join("=", item.Key, item.Value));
	}

	private sealed class ToDictionary : DictionaryConverter<IEnumerable<KeyValuePair<string, string>>>
	{
		public ToDictionary()
			: base(nameof(ToDictionary))
		{
		}

		public override IEnumerable<KeyValuePair<string, string>>? Convert([CanBeNull] IEnumerable<KeyValuePair<string, string>>? source) => source;
	}

	private sealed class ToExposedPorts : DictionaryConverter<IEnumerable<KeyValuePair<string, EmptyStruct>>>
	{
		public ToExposedPorts()
			: base(nameof(ToExposedPorts))
		{
		}

		public override IEnumerable<KeyValuePair<string, EmptyStruct>>? Convert([CanBeNull] IEnumerable<KeyValuePair<string, string>>? source) => source?.Select(exposedPort => new KeyValuePair<string, EmptyStruct>(
																																							   GetQualifiedPort(exposedPort.Key), default));
	}

	private sealed class ToPortBindings : DictionaryConverter<IEnumerable<KeyValuePair<string, IList<PortBinding>>>>
	{
		public ToPortBindings()
			: base(nameof(ToPortBindings))
		{
		}

		public override IEnumerable<KeyValuePair<string, IList<PortBinding>>>? Convert([CanBeNull] IEnumerable<KeyValuePair<string, string>>? source) => source?.Select(portBinding => new KeyValuePair<string, IList<PortBinding>>(
																																									  GetQualifiedPort(portBinding.Key), new[] { new PortBinding { HostPort = portBinding.Value } }));
	}
}
