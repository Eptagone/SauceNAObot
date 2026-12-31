// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Globalization;
using System.Reflection;
using System.Resources;
using Microsoft.Extensions.Localization;

namespace SauceNAO.App.Resources;

/// <summary>
/// Thread-safe resource localizer that accepts an explicit culture per lookup.
/// </summary>
sealed class BetterStringLocalizer(
    ResourceManager resourceManager,
    Assembly resourceAssembly,
    string baseName,
    IResourceNamesCache resourceNamesCache,
    ILogger logger
)
    : ResourceManagerStringLocalizer(
        resourceManager,
        resourceAssembly,
        baseName,
        resourceNamesCache,
        logger
    )
{
    private readonly string baseName = baseName;

    public LocalizedString GetString(string name, CultureInfo? culture)
    {
        var value = this.GetStringSafely(name, culture);

        return new LocalizedString(
            name,
            value ?? name,
            resourceNotFound: value == null,
            searchedLocation: this.baseName
        );
    }

    public LocalizedString GetString(string name, CultureInfo? culture, params object[] arguments)
    {
        var format = this.GetStringSafely(name, culture);
        var value = string.Format(culture ?? CultureInfo.CurrentCulture, format ?? name, arguments);

        return new LocalizedString(
            name,
            value,
            resourceNotFound: format == null,
            searchedLocation: this.baseName
        );
    }
}

sealed class BetterStringLocalizer<TResourceSource>(
    IBetterStringLocalizerFactory factory,
    CultureContext cultureContext
) : IBetterStringLocalizer<TResourceSource>
{
    private readonly BetterStringLocalizer localizer = (BetterStringLocalizer)
        factory.Create(typeof(TResourceSource));

    public LocalizedString this[string name] =>
        this.localizer.GetString(name, cultureContext.Culture);

    public LocalizedString this[string name, params object[] arguments] =>
        this.localizer.GetString(name, cultureContext.Culture, arguments);

    /// <inheritdoc />
    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) =>
        this.localizer.GetAllStrings(includeParentCultures);

    /// <inheritdoc />
    public void ChangeCulture(CultureInfo? culture) => cultureContext.Culture = culture;

    /// <inheritdoc />
    public void ChangeCulture(string languageCode) => cultureContext.SetCulture(languageCode);
}
