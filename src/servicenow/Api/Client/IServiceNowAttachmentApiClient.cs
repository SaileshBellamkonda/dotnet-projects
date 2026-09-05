// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Defines HTTP client interface for ServiceNow Attachment API operations.
/// </summary>
/// <remarks>
/// Supports uploading file attachments to ServiceNow records via multipart form data and raw binary stream. All methods are asynchronous with <see cref="CancellationToken"/> support.
/// The client only uploads: it has no operation to list, download or delete an attachment.
/// </remarks>
/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/zurich/rest/c_AttachmentAPI">ServiceNow Attachment API Documentation</seealso>
[Headers("Accept: application/json", "Content-Type: application/json")]
public interface IServiceNowAttachmentApiClient
{
	/// <summary>
	/// Uploads a file attachment to a ServiceNow record using multipart form data.
	/// </summary>
	/// <param name="tableName">The name of the ServiceNow table the attachment is associated with.</param>
	/// <param name="sysId">The unique system ID of the record to attach the file to.</param>
	/// <param name="uploadFile">The file stream part containing the file content, file name, and content type.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the created attachment metadata.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Uses multipart/form-data encoding. The <paramref name="uploadFile"/> must include the file name and MIME content type.
	/// Uses the default ServiceNow API version (<c>/api/now/attachment/upload</c>).
	/// </para>
	/// <para>
	/// When the HTTP client has the retry handler of the <c>AddServiceNow*ApiClient</c> registrations, an upload that ServiceNow rejects with 429 is sent again, which needs a stream that
	/// can be rewound (<see cref="Stream.CanSeek"/>, such as a <see cref="MemoryStream"/> or a <see cref="FileStream"/>). For a stream that cannot, the retry fails with an <see cref="InvalidOperationException"/>
	/// carried by the response's <c>Error</c>; buffer such a stream before the call to make the upload retryable.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Multipart]
	[Post("/api/now/attachment/upload")]
	Task<ApiResponse<ServiceNowAttachmentInfo>> UploadAttachmentAsync(
		[AliasAs("table_name")] string tableName,
		[AliasAs("table_sys_id")] string sysId,
		[AliasAs("uploadFile")] StreamPart uploadFile,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Uploads a file attachment to a ServiceNow record using multipart form data and a specific API version.
	/// </summary>
	/// <param name="tableName">The name of the ServiceNow table the attachment is associated with.</param>
	/// <param name="sysId">The unique system ID of the record to attach the file to.</param>
	/// <param name="uploadFile">The file stream part containing the file content, file name, and content type.</param>
	/// <param name="apiVersion">The ServiceNow API version to use (e.g. <c>v1</c>, <c>v2</c>).</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the created attachment metadata.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Uses multipart/form-data encoding. The <paramref name="uploadFile"/> must include the file name and MIME content type.
	/// </para>
	/// <para>
	/// A 429 retry of the upload needs a stream that can be rewound; see <see cref="UploadAttachmentAsync(string, string, StreamPart, CancellationToken)"/>.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Multipart]
	[Post("/api/now/{api_version}/attachment/upload")]
	Task<ApiResponse<ServiceNowAttachmentInfo>> UploadAttachmentAsync(
		[AliasAs("table_name")] string tableName,
		[AliasAs("table_sys_id")] string sysId,
		[AliasAs("uploadFile")] StreamPart uploadFile,
		[AliasAs("api_version")] string apiVersion,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Uploads a file attachment to a ServiceNow record using a raw binary stream.
	/// </summary>
	/// <param name="tableName">The name of the ServiceNow table the attachment is associated with.</param>
	/// <param name="sysId">The unique system ID of the record to attach the file to.</param>
	/// <param name="fileName">The file name to assign to the attachment in ServiceNow.</param>
	/// <param name="file">The raw binary stream of the file content to upload.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the created attachment metadata.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Sends the file as a raw binary body (<c>application/octet-stream</c>) rather than multipart form data.
	/// Use <see cref="UploadAttachmentAsync(string, string, StreamPart, CancellationToken)"/> when
	/// multipart/form-data encoding is required.
	/// Uses the default ServiceNow API version (<c>/api/now/attachment/file</c>).
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Post("/api/now/attachment/file")]
	Task<ApiResponse<ServiceNowAttachmentInfo>> CreateAttachmentFileAsync(
		[Query][AliasAs("table_name")] string tableName,
		[Query][AliasAs("table_sys_id")] string sysId,
		[Query][AliasAs("file_name")] string fileName,
		[Body] Stream file,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Uploads a file attachment to a ServiceNow record using a raw binary stream and a specific API version.
	/// </summary>
	/// <param name="tableName">The name of the ServiceNow table the attachment is associated with.</param>
	/// <param name="sysId">The unique system ID of the record to attach the file to.</param>
	/// <param name="fileName">The file name to assign to the attachment in ServiceNow.</param>
	/// <param name="file">The raw binary stream of the file content to upload.</param>
	/// <param name="apiVersion">The ServiceNow API version to use (e.g. <c>v1</c>, <c>v2</c>).</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the created attachment metadata.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Sends the file as a raw binary body (<c>application/octet-stream</c>) rather than multipart form data.
	/// Use <see cref="UploadAttachmentAsync(string, string, StreamPart, string, CancellationToken)"/> when
	/// multipart/form-data encoding is required.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Post("/api/now/{api_version}/attachment/file")]
	Task<ApiResponse<ServiceNowAttachmentInfo>> CreateAttachmentFileAsync(
		[Query][AliasAs("table_name")] string tableName,
		[Query][AliasAs("table_sys_id")] string sysId,
		[Query][AliasAs("file_name")] string fileName,
		[Body] Stream file,
		[AliasAs("api_version")] string apiVersion,
		CancellationToken cancellationToken = default);
}
