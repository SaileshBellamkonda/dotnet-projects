// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Unified HTTP client interface for ServiceNow REST API combining Table, Import Set, and Attachment operations.
/// </summary>
/// <remarks>
/// <para>
/// Aggregates <see cref="IServiceNowTableApiClient"/>, <see cref="IServiceNowImportApiClient"/>, and <see cref="IServiceNowAttachmentApiClient"/>
/// into a single interface, enabling consumers to use all ServiceNow API capabilities through one client instance.
/// </para>
/// <para>
/// Register using <see cref="ServiceNowServiceCollectionExtensions.AddServiceNowApiClient"/> and inject by key via <c>[FromKeyedServices]</c>.
/// </para>
/// </remarks>
/// <seealso cref="IServiceNowTableApiClient"/>
/// <seealso cref="IServiceNowImportApiClient"/>
/// <seealso cref="IServiceNowAttachmentApiClient"/>
public interface IServiceNowApiClient
	: IServiceNowTableApiClient,
		IServiceNowImportApiClient,
		IServiceNowAttachmentApiClient
{
}
