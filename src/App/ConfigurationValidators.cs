// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Microsoft.Extensions.Options;
using SauceNAO.Core.Configuration;

namespace SauceNAO.App;

sealed class AppConfigurationValidator : IValidateOptions<AppConfiguration>
{
    public ValidateOptionsResult Validate(string? name, AppConfiguration options)
    {
        var errors = new List<string>();

        if (
            !string.IsNullOrWhiteSpace(options.ApplicationUrl)
            && !ConfigurationValidationHelpers.IsHttpOrHttpsUrl(options.ApplicationUrl)
        )
        {
            errors.Add(
                $"{AppConfiguration.SectionName}:ApplicationUrl must be a valid absolute http or https URL."
            );
        }

        if (
            !string.IsNullOrWhiteSpace(options.SupportChatInvitationLink)
            && !ConfigurationValidationHelpers.IsHttpOrHttpsUrl(options.SupportChatInvitationLink)
        )
        {
            errors.Add(
                $"{AppConfiguration.SectionName}:SupportChatInvitationLink must be a valid absolute http or https URL."
            );
        }

        return errors.Count > 0
            ? ValidateOptionsResult.Fail(errors)
            : ValidateOptionsResult.Success;
    }
}

sealed class BotConfigurationValidator : IValidateOptions<BotConfiguration>
{
    public ValidateOptionsResult Validate(string? name, BotConfiguration options)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(options.BotToken))
        {
            errors.Add($"{BotConfiguration.SectionName}:BotToken is required.");
        }

        if (
            !string.IsNullOrWhiteSpace(options.WebhookUrl)
            && !ConfigurationValidationHelpers.IsHttpOrHttpsUrl(options.WebhookUrl)
        )
        {
            errors.Add(
                $"{BotConfiguration.SectionName}:WebhookUrl must be a valid absolute http or https URL."
            );
        }

        if (
            !string.IsNullOrWhiteSpace(options.ServerAddress)
            && !ConfigurationValidationHelpers.IsHttpOrHttpsUrl(options.ServerAddress)
        )
        {
            errors.Add(
                $"{BotConfiguration.SectionName}:ServerAddress must be a valid absolute http or https URL."
            );
        }

        return errors.Count > 0
            ? ValidateOptionsResult.Fail(errors)
            : ValidateOptionsResult.Success;
    }
}

internal static class ConfigurationValidationHelpers
{
    public static bool IsHttpOrHttpsUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
