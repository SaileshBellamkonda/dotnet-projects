// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Container;

/// <summary>One allowed image, or a family of them.</summary>
public sealed class ContainerImageOptions
{
	/// <summary>Gets or sets the reference with a tag or a digest.</summary>
	/// <value>
	/// Compared as written, with no registry added. <c>*</c> stands for any text without <c>/</c>, <c>:</c> and <c>@</c>, in the
	/// last part of the path or in the tag.
	/// </value>
	public string Image { get; set; } = string.Empty;

	/// <summary>Gets the environment variables the step fills itself, as name to <c>secret:{scheme}:{reference}</c>.</summary>
	/// <value>Empty by default. A request cannot name one of them.</value>
	public IDictionary<string, string> SecretEnvironment { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

	/// <summary>Gets or sets whether a request may give an image that has secrets a command or environment variables.</summary>
	/// <value><see langword="false"/> by default. Who may give either can read the secrets. An image without secrets takes both.</value>
	public bool AllowRequestInput { get; set; }
}
