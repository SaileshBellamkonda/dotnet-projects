// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Settings of the acknowledge links in pages.
/// </summary>
public sealed class OpsRotaPlusAcknowledgeLinkOptions
{
	/// <summary>Gets or sets the address under which people reach the acknowledge route.</summary>
	/// <value>An absolute <c>https</c> address of at most 200 characters, without a query or a fragment. It is required.</value>
	public Uri? PublicBaseAddress { get; set; }

	/// <summary>Gets the channels that get a link besides e-mail, SMS and push.</summary>
	/// <value>
	/// The channels; empty by default. A page to a shared channel is composed for no user and carries no link, and a voice
	/// call cannot carry one.
	/// </value>
	public IList<NotificationType> AcknowledgeLinkChannels { get; } = [];

	/// <summary>Gets or sets the longest text message with a link. The text before the link is cut to make room.</summary>
	/// <value>The number of characters; the default is 480, and it is from 320 to <see cref="AlertMessage.MaxBodyLength"/>.</value>
	public int MaxSmsBodyLength { get; set; } = 480;
}
