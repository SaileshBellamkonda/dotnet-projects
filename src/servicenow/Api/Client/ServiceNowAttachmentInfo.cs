// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Represents metadata for a file attachment stored in ServiceNow.
/// </summary>
/// <remarks>
/// <para>
/// Maps to the ServiceNow Attachment API response payload.
/// Date/time string properties (e.g., <see cref="SysCreatedOn"/>) are exposed as parsed <see cref="DateTime"/>
/// values via companion properties (e.g., <see cref="SysCreatedOnDateTime"/>).
/// </para>
/// </remarks>
public sealed class ServiceNowAttachmentInfo
{
	/// <summary>Gets or sets the average color of an image attachment.</summary>
	/// <value>A hex color string representing the average image color, or <see langword="null"/> if not applicable.</value>
	[JsonPropertyName("average_image_color")]
	public string? AverageImageColor { get; set; }

	/// <summary>Gets or sets whether the attachment is stored in compressed form.</summary>
	/// <value><c>"true"</c> if the attachment is compressed; otherwise, <c>"false"</c>.</value>
	[JsonPropertyName("compressed")]
	public string? Compressed { get; set; }

	/// <summary>Gets or sets the MIME content type of the attachment.</summary>
	/// <value>The MIME type string (e.g., <c>"application/pdf"</c>), or <see langword="null"/> if not set.</value>
	[JsonPropertyName("content_type")]
	public string? ContentType { get; set; }

	/// <summary>Gets or sets the display name of the user who created the attachment.</summary>
	/// <value>The full name of the creator, or <see langword="null"/> if not available.</value>
	[JsonPropertyName("created_by_name")]
	public string? CreatedByName { get; set; }

	/// <summary>Gets or sets the URL to download the attachment file.</summary>
	/// <value>The absolute URL for downloading the attachment, or <see langword="null"/> if not available.</value>
	[JsonPropertyName("download_link")]
	public string? DownloadLink { get; set; }

	/// <summary>Gets or sets the original file name of the attachment.</summary>
	/// <value>The file name including extension, or <see langword="null"/> if not set.</value>
	[JsonPropertyName("file_name")]
	public string? FileName { get; set; }

	/// <summary>Gets or sets the height of an image attachment in pixels.</summary>
	/// <value>The image height as a string (e.g., <c>"1080"</c>), or <see langword="null"/> if not an image.</value>
	[JsonPropertyName("image_height")]
	public string? ImageHeight { get; set; }

	/// <summary>Gets or sets the width of an image attachment in pixels.</summary>
	/// <value>The image width as a string (e.g., <c>"1920"</c>), or <see langword="null"/> if not an image.</value>
	[JsonPropertyName("image_width")]
	public string? ImageWidth { get; set; }

	/// <summary>Gets or sets the uncompressed file size in bytes.</summary>
	/// <value>The file size as a string (e.g., <c>"204800"</c>), or <see langword="null"/> if not available.</value>
	[JsonPropertyName("size_bytes")]
	public string? SizeBytes { get; set; }

	/// <summary>Gets or sets the compressed file size in bytes.</summary>
	/// <value>The compressed size as a string, or <see langword="null"/> if the file is not compressed.</value>
	[JsonPropertyName("size_compressed")]
	public string? SizeCompressed { get; set; }

	/// <summary>Gets or sets the username of the user who created the attachment.</summary>
	/// <value>The ServiceNow username of the creator, or <see langword="null"/> if not available.</value>
	[JsonPropertyName("sys_created_by")]
	public string? SysCreatedBy { get; set; }

	/// <summary>Gets or sets the creation timestamp of the attachment as a string.</summary>
	/// <value>A date/time string in <c>yyyy-MM-dd HH:mm:ss</c> format, or <see langword="null"/> if not set.</value>
	/// <remarks>Use <see cref="SysCreatedOnDateTime"/> to access the parsed <see cref="DateTime"/> value.</remarks>
	[JsonPropertyName("sys_created_on")]
	public string? SysCreatedOn { get; set; }

	/// <summary>Gets the creation timestamp parsed as a <see cref="DateTime"/>.</summary>
	/// <value>
	/// A <see cref="DateTime"/> parsed from <see cref="SysCreatedOn"/> assuming UTC, or <see langword="null"/>
	/// if <see cref="SysCreatedOn"/> is absent or cannot be parsed.
	/// </value>
	/// <remarks>
	/// <para>
	/// Parsing assumes UTC via <see cref="System.Globalization.DateTimeStyles.AssumeUniversal"/> using the format <c>yyyy-MM-dd HH:mm:ss</c>.
	/// Returns <see langword="null"/> when <see cref="SysCreatedOn"/> is absent, empty, or does not match the expected format.
	/// </para>
	/// </remarks>
	public DateTime? SysCreatedOnDateTime
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(SysCreatedOn)
				&& DateTime.TryParseExact(
					SysCreatedOn,
					"yyyy-MM-dd HH:mm:ss",
					CultureInfo.InvariantCulture,
					DateTimeStyles.AssumeUniversal,
					out DateTime dt
				)
			)
			{
				return dt;
			}
			return null;
		}
	}

	/// <summary>Gets or sets the unique system identifier of the attachment.</summary>
	/// <value>The ServiceNow sys_id GUID string, or <see langword="null"/> if not available.</value>
	[JsonPropertyName("sys_id")]
	public string? SysId { get; set; }

	/// <summary>Gets or sets the number of times the attachment record has been modified.</summary>
	/// <value>The modification count as a string, or <see langword="null"/> if not available.</value>
	[JsonPropertyName("sys_mod_count")]
	public string? SysModCount { get; set; }

	/// <summary>Gets or sets the tags associated with the attachment.</summary>
	/// <value>A comma-separated string of tag names, or <see langword="null"/> if no tags are assigned.</value>
	[JsonPropertyName("sys_tags")]
	public string? SysTags { get; set; }

	/// <summary>Gets or sets the username of the user who last updated the attachment.</summary>
	/// <value>The ServiceNow username of the last updater, or <see langword="null"/> if not available.</value>
	[JsonPropertyName("sys_updated_by")]
	public string? SysUpdatedBy { get; set; }

	/// <summary>Gets or sets the last update timestamp of the attachment as a string.</summary>
	/// <value>A date/time string in <c>yyyy-MM-dd HH:mm:ss</c> format, or <see langword="null"/> if not set.</value>
	/// <remarks>Use <see cref="SysUpdatedOnDateTime"/> to access the parsed <see cref="DateTime"/> value.</remarks>
	[JsonPropertyName("sys_updated_on")]
	public string? SysUpdatedOn { get; set; }

	/// <summary>Gets the last update timestamp parsed as a <see cref="DateTime"/>.</summary>
	/// <value>
	/// A <see cref="DateTime"/> parsed from <see cref="SysUpdatedOn"/> assuming UTC, or <see langword="null"/>
	/// if <see cref="SysUpdatedOn"/> is absent or cannot be parsed.
	/// </value>
	/// <remarks>
	/// <para>
	/// Parsing assumes UTC via <see cref="System.Globalization.DateTimeStyles.AssumeUniversal"/> using the format <c>yyyy-MM-dd HH:mm:ss</c>.
	/// Returns <see langword="null"/> when <see cref="SysUpdatedOn"/> is absent, empty, or does not match the expected format.
	/// </para>
	/// </remarks>
	public DateTime? SysUpdatedOnDateTime
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(SysUpdatedOn)
				&& DateTime.TryParseExact(
					SysUpdatedOn,
					"yyyy-MM-dd HH:mm:ss",
					CultureInfo.InvariantCulture,
					DateTimeStyles.AssumeUniversal,
					out DateTime dt
				)
			)
			{
				return dt;
			}
			return null;
		}
	}

	/// <summary>Gets or sets the name of the ServiceNow table the attachment is associated with.</summary>
	/// <value>The table name (e.g., <c>"incident"</c>), or <see langword="null"/> if not set.</value>
	[JsonPropertyName("table_name")]
	public string? TableName { get; set; }

	/// <summary>Gets or sets the sys_id of the record the attachment is associated with.</summary>
	/// <value>The sys_id GUID string of the parent record, or <see langword="null"/> if not set.</value>
	[JsonPropertyName("table_sys_id")]
	public string? TableSysId { get; set; }

	/// <summary>Gets or sets the display name of the user who last updated the attachment.</summary>
	/// <value>The full name of the last updater, or <see langword="null"/> if not available.</value>
	[JsonPropertyName("updated_by_name")]
	public string? UpdatedByName { get; set; }
}
