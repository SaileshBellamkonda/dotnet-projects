// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers;

public sealed partial class UmbrellaVerbsTests
{
	// A builder that records the name of every member that is used on it, and the arguments of the calls that change the scope, and changes nothing, so a verb that touches the scope it receives, even to read a property, leaves a trace.
	private sealed class RecordingDriversBuilder : IDriversBuilder
	{
		private readonly ServiceCollection _services = new();

		public List<string> Calls { get; } = [];

		public List<(string Owner, DriverDefinition Driver)> Added { get; } = [];

		public List<(string Owner, string DeviceType)> Removed { get; } = [];

		public IServiceCollection Services
		{
			get
			{
				Calls.Add(nameof(Services));
				return _services;
			}
		}

		public string? Name
		{
			get
			{
				Calls.Add(nameof(Name));
				return null;
			}
		}

		public IDriversBuilder Add(string owner, DriverDefinition driver)
		{
			Calls.Add(nameof(Add));
			Added.Add((owner, driver));
			return this;
		}

		public IDriversBuilder Remove(string owner, string deviceType)
		{
			Calls.Add(nameof(Remove));
			Removed.Add((owner, deviceType));
			return this;
		}

		public IDriversBuilder RemoveGroup(string owner, string group)
		{
			Calls.Add(nameof(RemoveGroup));
			return this;
		}

		public IDriversBuilder Update(string owner, string deviceType, Func<DriverDefinition, DriverDefinition> change)
		{
			Calls.Add(nameof(Update));
			return this;
		}
	}
}
