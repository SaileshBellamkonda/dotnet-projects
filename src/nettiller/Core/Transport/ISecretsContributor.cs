// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// Supplies secret values of a session protocol that a layer above Core removes from the text it returns: the password of a jump host, for example, which the options of the protocol hold and Core does not know.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it is for.</b> Core scrubs the secrets it uses from its own messages. The layers that return text to a caller (the workflow steps and the Durable Task activities) are the second line: they scrub the secrets of the
/// Core options of the credential domain, and ask the contributors of the domain for the secrets that belong to the protocol. A secret the protocol holds is therefore protected without the layer referencing the protocol package.
/// </para>
/// <para>
/// <b>Registration.</b> The verb that selects a protocol registers the contributor of that protocol for its credential domain: unkeyed for the default domain, and keyed by the service key of the builder
/// (<see cref="IFeatureBuilder.Name"/>) for a named one. A layer reads the contributors of its own domain and never those of another. Selecting another protocol in the domain removes the contributors of the domain together
/// with the transport factory and the <see cref="TransportDescriptor"/> (<see cref="NetTillerBuilderExtensions.UseCustomProtocol(INetTillerBuilder, string, TransportDescriptor, IDeviceTransportFactory)"/>), so a protocol that supplies
/// secrets registers its contributor after that call. A protocol with no secrets of its own registers none. The descriptor stays declarative and carries no secrets.
/// </para>
/// <para>
/// <b>Contract.</b> An implementation:
/// </para>
/// <list type="bullet">
/// <item><description>is registered as a singleton and may be called by many callers at once, so it <b>must be thread-safe</b>;</description></item>
/// <item><description>returns the values as they are used, whole and unchanged: a multi-line value such as a PEM private key is returned as one string, because the layer that scrubs it removes it as a whole and line by line and
/// decides by the length of the whole value and of each line;</description></item>
/// <item><description>reads the current values each time <see cref="GetSecrets"/> is called and does not cache them, because the options it reads can change while the host runs;</description></item>
/// <item><description>never returns the names or the references of secrets, only the secret values, and <b>never logs or prints</b> them.</description></item>
/// </list>
/// <para>
/// <b>When it is called.</b> A layer calls <see cref="GetSecrets"/> when it creates the object that runs an operation (the step or activity executor), which for a transient registration is once for each resolution, and not at
/// registration. A value that is <see langword="null"/>, empty or very short is ignored by the layer. An exception thrown by <see cref="GetSecrets"/> reaches the caller that resolves the object; it is not swallowed, because
/// a layer that could not learn its secrets must not run as if it had none.
/// </para>
/// </remarks>
public interface ISecretsContributor
{
	/// <summary>
	/// Gets the secret values of the protocol for the credential domain that the contributor was registered for.
	/// </summary>
	/// <returns>
	/// The whole, raw secret values. A value may be <see langword="null"/> (an option that is not set); the sequence may be empty and is never <see langword="null"/>.
	/// </returns>
	/// <remarks>
	/// The order is not significant, and a value that is returned more than once is removed once.
	/// </remarks>
	IEnumerable<string?> GetSecrets();
}
