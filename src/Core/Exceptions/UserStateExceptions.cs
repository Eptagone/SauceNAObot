// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Telegram.BotAPI.AvailableTypes;

namespace SauceNAO.Core.Exceptions;

/// <summary>
/// Base class for all exceptions thrown by the bot when processing a user state
/// </summary>
/// <param name="receivedMessage">The message sent by the user that triggered the exception</param>
/// <param name="innerException">The inner exception, if any</param>
public abstract class UserStateException(Message receivedMessage, Exception? innerException = null)
    : MessageException(receivedMessage, innerException) { }

/// <summary>
/// Thrown when the user has cancelled the current user state
/// </summary>
/// <param name="receivedMessage">The message sent by the user that triggered the exception</param>
public sealed class UserStateCancelledException(Message receivedMessage)
    : UserStateException(receivedMessage) { }

/// <summary>
/// Thrown when the user attempts to use a command that is not allowed in the current user state
/// </summary>
/// <param name="receivedMessage">The message sent by the user that triggered the exception</param>
public sealed class UserStateDisallowedCommandException(Message receivedMessage)
    : UserStateException(receivedMessage) { }
