// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// Tells <see cref="TemplateEngineRegistration.AddTo"/> which of the packs that a templates scope holds were put there by a verb that adds a whole group of packs, and not by the host asking for that pack by name.
/// </summary>
/// <remarks>
/// <para>
/// A verb that adds several packs at once (the verb of an umbrella package that adds the default templates of every vendor) calls <see cref="Mark"/> for each pack it added, after the call that added it. The engine's registration then counts the platforms
/// of such a pack as content of the engine's own and not as an explicit claim, so a host that applies the verb to two engines, or applies it to one engine and asks the other for the same vendor pack with the verb of the vendor, does not
/// start with a problem for every platform the two engines share: the pack that the host asked for answers before the pack that the group added, whichever engine was registered first, and two packs that were both added by a group are information.
/// Two packs that the host asked for by name on one platform are still a problem.
/// </para>
/// <para>
/// The marks belong to one templates scope, matched by reference, so the same pack on another scope is not marked, and they are kept for as long as the scope is alive and are not a service of the container: marking writes nothing to the service
/// collection and nothing to the feature log.
/// </para>
/// <para>
/// Two limits are known and are kept on purpose, both in the direction that never starts a host with a problem that is not there: a start that should have failed is reported as information, and the reverse does not happen. First, a mark is by pack id and
/// stays when the pack is removed and added again on the same scope, so a host that removes a group pack and then asks for the pack by name has it counted with the group, and two engines that each hold such a pack are information and not a problem.
/// Second, the mark does not know which pack it was made for: a different pack that is added under the same id (an engine that replaces a pack by its id) is counted with the group too, with the same effect. A later ruling may close
/// either limit, for example with a call that clears a mark when a vendor verb asks for the pack by name.
/// </para>
/// <para>
/// The duty of an engine: pass <see cref="TemplateEngineRegistration.AddTo"/> the same scope instance that the engine handed to the callback of the host, because the verbs mark that instance. An engine that hands the callback one scope and registers
/// with another sees no mark, and counts every pack of a group as an explicit claim; two such engines then get a problem for a pack that the host never asked either of them for by name.
/// </para>
/// </remarks>
public static class TemplatePackGroups
{
	private static readonly ConditionalWeakTable<ITemplatesBuilder, HashSet<string>> _marks = new();

	/// <summary>Marks a pack of a templates scope as added by a group verb.</summary>
	/// <param name="templates">The templates scope that holds the pack: the one that <see cref="TemplateEngineRegistration.AddTo"/> receives.</param>
	/// <param name="packId">The <see cref="TemplatePack.Id"/> of the pack that the group verb added to <paramref name="templates"/>.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> or <paramref name="packId"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="packId"/> is blank.</exception>
	/// <remarks>Marking a pack that the scope does not hold, or marking a pack twice, changes nothing that a registration notices.</remarks>
	public static ITemplatesBuilder Mark(ITemplatesBuilder templates, string packId)
	{
		ArgumentNullException.ThrowIfNull(templates);
		ArgumentException.ThrowIfNullOrWhiteSpace(packId);

		HashSet<string> marked = _marks.GetValue(templates, static _ => new HashSet<string>(StringComparer.Ordinal));
		lock (marked)
		{
			_ = marked.Add(packId);
		}

		return templates;
	}

	/// <summary>Gets the ids of the packs of a templates scope that group verbs marked, as they are now.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>A copy of the marked ids, compared ordinally as pack ids are; empty when nothing was marked on <paramref name="templates"/>.</returns>
	internal static HashSet<string> MarkedOn(ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		if (!_marks.TryGetValue(templates, out HashSet<string>? marked))
		{
			return new HashSet<string>(StringComparer.Ordinal);
		}

		lock (marked)
		{
			return new HashSet<string>(marked, StringComparer.Ordinal);
		}
	}
}
