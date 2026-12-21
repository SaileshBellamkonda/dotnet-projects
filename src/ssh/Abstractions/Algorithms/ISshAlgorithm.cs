// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// An algorithm that two peers negotiate by name.
/// </summary>
/// <remarks>
/// <para>
/// The libraries register their own algorithms through the same contracts a consumer uses. An implementation can have
/// any valid name, a standard one the libraries do not ship included, or a private one of the form
/// <c>name@domain</c>.
/// </para>
/// <para>
/// A registered instance is shared by all connections of its host, so it is immutable and safe to call from several
/// threads at once. State that belongs to one connection lives in the objects it creates or in the locals of a call.
/// What an instance declares does not change after registration.
/// </para>
/// <para>
/// Specification: RFC 4251 section 6.
/// </para>
/// </remarks>
public interface ISshAlgorithm
{
	/// <summary>Gets the name the algorithm is negotiated under.</summary>
	/// <value>Printable US-ASCII, 1 to 64 characters, case-sensitive.</value>
	string Name { get; }
}
