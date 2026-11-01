// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Where one folder of vendor templates lies, and which drivers it belongs to: the unit that the aggregate template tests run over.
/// </summary>
/// <remarks>
/// The list of folders holds one entry for each vendor project that ships templates, found from the project closure of the aggregate test project, so a new vendor changes the data that the tests read and no test code. The template engine holds no template,
/// so it has no folder of this kind; its platform file is read on its own.
/// </remarks>
/// <param name="Name">The name of the vendor: the part of the project name after <c>NetTiller.Drivers.</c>.</param>
/// <param name="TemplatesDirectory">The folder that holds the templates, the catalog, <c>NTC_TEMPLATES_VERSION</c>, <c>LICENSE</c> and the platform file.</param>
/// <param name="PlatformFile">The platform file of the folder.</param>
/// <param name="DriverAssembly">The simple name of the assembly that defines the drivers of the vendor.</param>
internal sealed record VendorTemplateFolder(string Name, string TemplatesDirectory, string PlatformFile, string DriverAssembly);
