// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Reflection;
using System.Resources;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace SauceNAO.App.Resources;

/// <inheritdoc />
sealed class BetterStringLocalizerFactory(
    IOptions<LocalizationOptions> localizationOptions,
    ILoggerFactory loggerFactory
)
    : ResourceManagerStringLocalizerFactory(localizationOptions, loggerFactory),
        IBetterStringLocalizerFactory
{
    private readonly ILoggerFactory loggerFactory = loggerFactory;
    private readonly IResourceNamesCache resourceNamesCache = new ResourceNamesCache();

    protected override ResourceManagerStringLocalizer CreateResourceManagerStringLocalizer(
        Assembly assembly,
        string baseName
    ) =>
        new BetterStringLocalizer(
            new ResourceManager(baseName, assembly),
            assembly,
            baseName,
            this.resourceNamesCache,
            this.loggerFactory.CreateLogger<BetterStringLocalizer>()
        );
}
