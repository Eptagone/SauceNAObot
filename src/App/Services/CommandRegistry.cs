// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Telegram.BotAPI.Extensions.Commands;

namespace SauceNAO.App.Services;

/// <summary>
/// Precomputed lookup table mapping command names and aliases to their handler types.
/// </summary>
sealed class CommandRegistry
{
    private readonly FrozenDictionary<string, Type> commandMap;

    public CommandRegistry(IEnumerable<Type> commandHandlerTypes)
    {
        var map = new Dictionary<string, Type>(StringComparer.Ordinal);
        foreach (var type in commandHandlerTypes)
        {
            var aliases = type.GetCustomAttributes<BotCommandAttribute>(inherit: false)
                .SelectMany(a => a.Aliases.Concat([a.Command]))
                .Concat(
                    type.GetCustomAttributes<LocalizedBotCommandAttribute>(inherit: false)
                        .Select(a => a.Command)
                )
                .Where(a => !string.IsNullOrEmpty(a))
                .Distinct();

            foreach (var alias in aliases)
            {
                map.TryAdd(alias!, type);
            }
        }

        this.commandMap = map.ToFrozenDictionary(StringComparer.Ordinal);
    }

    public bool TryGetCommandType(string commandName, [NotNullWhen(true)] out Type? commandType) =>
        this.commandMap.TryGetValue(commandName, out commandType);
}
