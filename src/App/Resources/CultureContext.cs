// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Globalization;

namespace SauceNAO.App.Resources;

/// <summary>
/// Holds the active localization culture for the current DI scope.
/// </summary>
sealed class CultureContext
{
    public CultureInfo? Culture { get; set; }

    public void SetCulture(string? languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode))
        {
            return;
        }

        try
        {
            this.Culture = CultureInfo.GetCultureInfo(languageCode);
        }
        catch (CultureNotFoundException)
        {
            // Ignore invalid language codes stored in user/chat profiles.
        }
    }
}
