// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Provides a source-generated <see cref="JsonSerializerContext"/> for ServiceNow API types,
/// enabling ahead-of-time (AOT) compatible JSON serialization and deserialization.
/// </summary>
/// <remarks>
/// <para>
/// Registers all ServiceNow DTOs and enumerations used by this library so that
/// System.Text.Json can serialize and deserialize them without runtime reflection.
/// </para>
/// <para>
/// The context is configured with the following options: no indented output, unknown members
/// are skipped, enum values are serialized as strings, and properties with default values
/// are omitted from serialized output. These options apply to <see cref="Default"/>; a context built over other options follows those.
/// </para>
/// <para>
/// The list is also what a client registered without settings can send and read: see <see cref="ServiceNowServiceCollectionExtensions"/>.
/// </para>
/// </remarks>
[JsonSourceGenerationOptions(
	WriteIndented = false,
	UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
	IgnoreReadOnlyProperties = false,
	DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
	PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate,
	UseStringEnumConverter = true
)]
[JsonSerializable(typeof(ServiceNowAttachmentInfo))]
[JsonSerializable(typeof(ServiceNowEnums.DisplayValuePreference))]
[JsonSerializable(typeof(ServiceNowFieldData))]
[JsonSerializable(typeof(ServiceNowImportSetResponse))]
[JsonSerializable(typeof(ServiceNowImportSetResultItem))]
[JsonSerializable(typeof(ServiceNowParmsExtended))]
[JsonSerializable(typeof(ServiceNowParms))]
[JsonSerializable(typeof(ServiceNowResult<ServiceNowFieldData>))]
[JsonSerializable(typeof(ServiceNowResult<string>))]
[JsonSerializable(typeof(ServiceNowResultFieldDataValue))]
[JsonSerializable(typeof(ServiceNowResultStringValue))]
[JsonSerializable(typeof(Dictionary<string, ServiceNowFieldData>))]
[JsonSerializable(typeof(Dictionary<string, string>))]
// Bodies and results of the legacy table methods and of the Import Set client
[JsonSerializable(typeof(ServiceNowTableQueryResult))]
[JsonSerializable(typeof(ServiceNowTableRecordResult))]
[JsonSerializable(typeof(IDictionary<string, object>))]
[JsonSerializable(typeof(Dictionary<string, object>))]
// Lists, as the generic table methods read them
[JsonSerializable(typeof(IEnumerable<Dictionary<string, object>>))]
[JsonSerializable(typeof(IEnumerable<Dictionary<string, ServiceNowFieldData>>))]
[JsonSerializable(typeof(IEnumerable<Dictionary<string, string>>))]
[JsonSerializable(typeof(IEnumerable<JsonElement>))]
[JsonSerializable(typeof(IEnumerable<JsonNode>))]
[JsonSerializable(typeof(IEnumerable<JsonObject>))]
[JsonSerializable(typeof(IEnumerable<ServiceNowAttachmentInfo>))]
[JsonSerializable(typeof(IEnumerable<ServiceNowImportSetResultItem>))]
[JsonSerializable(typeof(IEnumerable<ServiceNowResult<ServiceNowFieldData>>))]
[JsonSerializable(typeof(IEnumerable<ServiceNowResult<string>>))]
[JsonSerializable(typeof(IEnumerable<ServiceNowResultFieldDataValue>))]
[JsonSerializable(typeof(IEnumerable<ServiceNowResultStringValue>))]
// Documents
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(JsonNode))]
[JsonSerializable(typeof(JsonObject))]
[JsonSerializable(typeof(JsonArray))]
// What a value of a dictionary record may be
[JsonSerializable(typeof(object))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(byte))]
[JsonSerializable(typeof(short))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(decimal))]
[JsonSerializable(typeof(DateTime))]
[JsonSerializable(typeof(DateTimeOffset))]
[JsonSerializable(typeof(DateOnly))]
[JsonSerializable(typeof(TimeOnly))]
[JsonSerializable(typeof(TimeSpan))]
[JsonSerializable(typeof(Guid))]
[JsonSerializable(typeof(Uri))]
[JsonSerializable(typeof(object[]))]
[JsonSerializable(typeof(string[]))]
[JsonSerializable(typeof(List<object>))]
[JsonSerializable(typeof(List<string>))]
public sealed partial class ServiceNowJsonSerializerContext : JsonSerializerContext;
