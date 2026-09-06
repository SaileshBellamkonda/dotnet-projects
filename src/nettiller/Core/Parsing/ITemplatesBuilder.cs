// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// The scope of the verbs that supply the template packs and the single templates that a template engine serves.
/// </summary>
/// <remarks>
/// <para>
/// A package that ships templates adds them with extension methods on this interface, so a package supplies templates without a reference to the engine that reads them. The interface is implemented by the engine, which defines what
/// each operation does and registers itself (<see cref="TemplateEngineRegistration"/>) once its builder has applied the operations of the host; NetTiller.Core names no engine type. The four operations take the owner first, a constant, the
/// full name of the assembly of the package that supplies the verb. Each returns this builder, for chaining.
/// </para>
/// <para>
/// A pack is identified by its <see cref="TemplatePack.Id"/>; a single template is identified by its platform and its name. The interface fixes the parameters of the operations and nothing about their effect.
/// </para>
/// </remarks>
public interface ITemplatesBuilder : IFeatureBuilder
{
	/// <summary>Gets the formats that the engine reads.</summary>
	/// <value>The ids of the content formats of the engine, compared ignoring case by <see cref="TemplateEngineRegistration.AddTo"/> against <see cref="TemplateVariant.Format"/>; never <see langword="null"/>.</value>
	IReadOnlyCollection<string> ReadableFormats { get; }

	/// <summary>Adds a pack.</summary>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly; one to 64 letters, digits, dots, hyphens or underscores.</param>
	/// <param name="pack">The pack to add.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/> or <paramref name="pack"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name.</exception>
	ITemplatesBuilder AddPack(string owner, TemplatePack pack);

	/// <summary>Removes a pack; what that means is defined by the engine that implements the interface.</summary>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly; one to 64 letters, digits, dots, hyphens or underscores.</param>
	/// <param name="packId">The <see cref="TemplatePack.Id"/> of the pack.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/> or <paramref name="packId"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, or <paramref name="packId"/> is blank.</exception>
	ITemplatesBuilder RemovePack(string owner, string packId);

	/// <summary>Updates one template; what that means is defined by the engine that implements the interface.</summary>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly; one to 64 letters, digits, dots, hyphens or underscores.</param>
	/// <param name="platform">The template platform of the template.</param>
	/// <param name="templateName">The name of the template within the platform.</param>
	/// <param name="content">The content, in the format of the engine; the interface does not interpret it.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/>, <paramref name="platform"/>, <paramref name="templateName"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, or <paramref name="platform"/> or <paramref name="templateName"/> is blank.</exception>
	ITemplatesBuilder UpdateTemplate(string owner, string platform, string templateName, string content);

	/// <summary>Removes one template; what that means is defined by the engine that implements the interface.</summary>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly; one to 64 letters, digits, dots, hyphens or underscores.</param>
	/// <param name="platform">The template platform of the template.</param>
	/// <param name="templateName">The name of the template within the platform.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/>, <paramref name="platform"/> or <paramref name="templateName"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, or <paramref name="platform"/> or <paramref name="templateName"/> is blank.</exception>
	ITemplatesBuilder RemoveTemplate(string owner, string platform, string templateName);
}
