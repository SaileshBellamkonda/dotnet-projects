// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations
{
	using System.Text.Json;

	internal static class DefaultJsonSerializerOptions
	{
		static DefaultJsonSerializerOptions()
		{
			Instance.Converters.Add(new JsonOrderedKeysConverter());
		}

		public static JsonSerializerOptions Instance { get; }
			= new JsonSerializerOptions();
	}
}
