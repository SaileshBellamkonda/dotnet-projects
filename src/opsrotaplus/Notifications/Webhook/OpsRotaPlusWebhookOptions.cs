// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Restricts the URLs the generic webhook adapter posts to.
/// </summary>
/// <remarks>
/// <para>
/// The caller of <see cref="IOpsRotaPlusWebhookNotificationService.SendWebhookAsync"/> supplies the URL, so a host that forwards URLs it does
/// not trust is open to server-side request forgery. The adapter does not block loopback or private network addresses: a host name can
/// resolve to a different address between a check and the request (DNS rebinding), which makes address filtering unreliable.
/// <see cref="AllowedHosts"/> is the control: the adapter posts only to the hosts it lists, so a host that sends webhooks must set it.
/// </para>
/// </remarks>
public sealed class OpsRotaPlusWebhookOptions
{
	/// <summary>
	/// Gets or sets a value indicating whether the adapter refuses a URL whose scheme is not <c>https</c>.
	/// </summary>
	/// <value><see langword="true"/> (the default) to allow <c>https</c> only; <see langword="false"/> to allow <c>http</c> as well.</value>
	public bool RequireHttps { get; set; } = true;

	/// <summary>
	/// Gets the hosts the adapter may post to; when empty, every URL is refused.
	/// </summary>
	/// <value>
	/// Exact host names, such as <c>hooks.example.com</c>, <c>*.example.com</c> for every subdomain of <c>example.com</c> (not
	/// <c>example.com</c> itself), or <c>*</c> for any host. The comparison ignores case, and an internationalized name is written in
	/// its ASCII (punycode) form.
	/// </value>
	/// <remarks>
	/// The HTTP client of the registration does not follow redirects, so an allowed host cannot send the request on to another one; a
	/// redirect answer then fails the send. Only when the list is the entry <c>*</c> alone, which restricts no host, are redirects followed.
	/// </remarks>
	public IList<string> AllowedHosts { get; } = [];
}
