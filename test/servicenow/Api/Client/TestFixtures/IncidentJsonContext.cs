// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.ServiceNow.Api.Client.TestFixtures;

/// <summary>
/// The source-generated context of the record type that stands for a type of a host.
/// </summary>
[JsonSerializable(typeof(ServiceNowTransformingHandlerTests.IncidentRecord))]
[JsonSerializable(typeof(IEnumerable<ServiceNowTransformingHandlerTests.IncidentRecord>))]
internal sealed partial class IncidentJsonContext : JsonSerializerContext
{
	/// <summary>
	/// Creates the settings that a host with this context passes to a registration, as the documentation of the registrations shows them.
	/// </summary>
	/// <returns>New settings over this context and <see cref="ServiceNowJsonSerializerContext"/>.</returns>
	internal static RefitSettings CreateSettings()
	{
		JsonSerializerOptions options = new(JsonSerializerDefaults.Web)
		{
			TypeInfoResolver = JsonTypeInfoResolver.Combine(Default, ServiceNowJsonSerializerContext.Default),
		};
		return new RefitSettings(new SystemTextJsonContentSerializer(options));
	}
}
