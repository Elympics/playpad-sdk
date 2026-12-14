#nullable enable

using System;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine;

namespace ElympicsPlayPad.Editor.UnityCli
{
    /// <summary>
    /// Keeps the old global names (<c>playpad_install_template</c>) of the commands in the <c>playpad</c> group (<c>playpad install_template</c>), for clients
    /// that still call them. Remove once the elympics-unity plugin's PlayPad floor is at least the first release with the <c>playpad</c> group.
    /// </summary>
    internal static class PlayPadDeprecatedCliAliases
    {
        private const string AliasGroup = CommandInfo.GlobalGroup;
        private const string AliasPrefix = PlayPadCliNames.Group + "_";

        // Dynamic registrations last until the domain reloads.
        [InitializeOnLoadMethod]
        private static void RegisterAliases()
        {
            foreach (var method in TypeCache.GetMethodsWithAttribute<CliCommandAttribute>())
            {
                if (method.DeclaringType?.Assembly != typeof(PlayPadDeprecatedCliAliases).Assembly)
                    continue;
                var command = method.GetCustomAttribute<CliCommandAttribute>();
                if (command?.Group != PlayPadCliNames.Group)
                    continue;
                try
                {
                    RegisterAlias(method, command);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
        }

        private static void RegisterAlias(MethodInfo method, CliCommandAttribute command)
        {
            var name = AliasPrefix + command.Name;
            var delegateType = Expression.GetDelegateType(method.GetParameters().Select(parameter => parameter.ParameterType).Append(method.ReturnType).ToArray());
            _ = CommandRegistry.UnregisterCommand(AliasGroup, name);
            CommandRegistry.RegisterCommand(AliasGroup, name, $"Deprecated: use `{PlayPadCliNames.Group} {command.Name}` instead. {command.Description}",
                Delegate.CreateDelegate(delegateType, method), command.MainThreadRequired, command.Tags, command.Effect);
        }
    }
}
