// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Clients
{
	using System;
	using System.Collections.Generic;
	using System.Diagnostics.CodeAnalysis;
	using System.Linq;

	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Models;
	using GoldBull.Berth.Networks;

	using JetBrains.Annotations;

	internal sealed class ContainerConfigurationConverter
	{
		private const string UdpProtocolSuffix = "/udp";

		private const string TcpProtocolSuffix = "/tcp";

		private const string SctpProtocolSuffix = "/sctp";

		private static readonly string[] Protocols = new[] { UdpProtocolSuffix, TcpProtocolSuffix, SctpProtocolSuffix };

		public ContainerConfigurationConverter(IContainerConfiguration configuration, bool includeEngineResources = true)
		{
			Entrypoint = new ToCollection().Convert(configuration.Entrypoint)?.ToList();
			Command = new ToCollection().Convert(configuration.Command)?.ToList();
			ExtraHosts = new ToCollection().Convert(configuration.ExtraHosts)?.ToList();
			Environments = new ToMappedList().Convert(configuration.Environments)?.ToList();
			Labels = new ToDictionary().Convert(configuration.Labels)?.ToDictionary(item => item.Key, item => item.Value);
			ExposedPorts = new ToExposedPorts().Convert(configuration.ExposedPorts)?.ToDictionary(item => item.Key, item => item.Value);
			PortBindings = new ToPortBindings().Convert(configuration.PortBindings)?.ToDictionary(item => item.Key, item => item.Value);
			// A network and a volume have a name only after they were created.
			Mounts = new ToMounts().Convert(includeEngineResources ? configuration.Mounts : [])?.ToList();
			Networks = new ToNetworks(configuration).Convert(includeEngineResources ? configuration.Networks : [])?.ToDictionary(item => item.Key, item => item.Value);
		}

		public IList<string>? Entrypoint { get; }

		public IList<string>? Command { get; }

		public IList<string>? ExtraHosts { get; }

		public IList<string>? Environments { get; }

		public IDictionary<string, string>? Labels { get; }

		public IDictionary<string, EmptyStruct>? ExposedPorts { get; }

		public IDictionary<string, IList<PortBinding>>? PortBindings { get; }

		public IList<Mount>? Mounts { get; }

		public IDictionary<string, EndpointSettings>? Networks { get; }

		[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The engine names a port protocol in lower case.")]
		public static string GetQualifiedPort(string containerPort)
		{
			return Array.Exists(Protocols, portSuffix => containerPort.EndsWith(portSuffix, StringComparison.OrdinalIgnoreCase))
				? containerPort.ToLowerInvariant() : containerPort + TcpProtocolSuffix;
		}

		private sealed class ToCollection : CollectionConverter<string, string>
		{
			public ToCollection()
				: base(nameof(ToCollection))
			{
			}

			public override IEnumerable<string>? Convert([CanBeNull] IEnumerable<string>? source)
			{
				return source;
			}
		}

		private sealed class ToMounts : CollectionConverter<IMount, Mount>
		{
			public ToMounts()
				: base(nameof(ToMounts))
			{
			}

			public override IEnumerable<Mount>? Convert([CanBeNull] IEnumerable<IMount>? source)
			{
				return source?.Select(mount =>
				{
					var readOnly = AccessMode.ReadOnly.Equals(mount.AccessMode);
					return new Mount { Type = mount.Type.Type, Source = mount.Source, Target = mount.Target, ReadOnly = readOnly };
				});
			}
		}

		private sealed class ToNetworks : CollectionConverter<INetwork, KeyValuePair<string, EndpointSettings>>
		{
			private readonly IContainerConfiguration _configuration;

			public ToNetworks(IContainerConfiguration configuration)
				: base(nameof(ToNetworks))
			{
				_configuration = configuration;
			}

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

			public override IEnumerable<string>? Convert([CanBeNull] IEnumerable<KeyValuePair<string, string>>? source)
			{
				return source?.Select(item => string.Join("=", item.Key, item.Value));
			}
		}

		private sealed class ToDictionary : DictionaryConverter<IEnumerable<KeyValuePair<string, string>>>
		{
			public ToDictionary()
				: base(nameof(ToDictionary))
			{
			}

			public override IEnumerable<KeyValuePair<string, string>>? Convert([CanBeNull] IEnumerable<KeyValuePair<string, string>>? source)
			{
				return source;
			}
		}

		private sealed class ToExposedPorts : DictionaryConverter<IEnumerable<KeyValuePair<string, EmptyStruct>>>
		{
			public ToExposedPorts()
				: base(nameof(ToExposedPorts))
			{
			}

			public override IEnumerable<KeyValuePair<string, EmptyStruct>>? Convert([CanBeNull] IEnumerable<KeyValuePair<string, string>>? source)
			{
				return source?.Select(exposedPort => new KeyValuePair<string, EmptyStruct>(
					GetQualifiedPort(exposedPort.Key), default));
			}
		}

		private sealed class ToPortBindings : DictionaryConverter<IEnumerable<KeyValuePair<string, IList<PortBinding>>>>
		{
			public ToPortBindings()
				: base(nameof(ToPortBindings))
			{
			}

			public override IEnumerable<KeyValuePair<string, IList<PortBinding>>>? Convert([CanBeNull] IEnumerable<KeyValuePair<string, string>>? source)
			{
				return source?.Select(portBinding => new KeyValuePair<string, IList<PortBinding>>(
					GetQualifiedPort(portBinding.Key), new[] { new PortBinding { HostPort = portBinding.Value } }));
			}
		}
	}
}
