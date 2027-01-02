// Copyright (c) 2026 Jianbin Liu and Unity2Foxglove contributors.
// SPDX-License-Identifier: Apache-2.0
//
// Module: Editor/Terun
// Purpose: Collects and validates UnityLinker link.xml type identities for [Terun] hosts and [TerunService] DTO graphs.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Terun;

namespace Unity.FoxgloveSDK.Editor
{
    internal static class TerunLinkXmlPreservation
    {
        internal static List<(string AsmName, string Ns, string ClassName)> CollectTerunTypesFromAssemblies(
            IEnumerable<Assembly> assemblies)
        {
            var types = new List<(string AsmName, string Ns, string ClassName)>();
            var seen = new HashSet<(string AsmName, string Ns, string ClassName)>();
            foreach (var asm in assemblies ?? Array.Empty<Assembly>())
            {
                if (asm == null)
                    continue;
                try
                {
                    foreach (var type in TerunCodeGenerator.LoadedTerunComponentTypes(asm))
                        TerunCodeGenerator.CollectLinkTypesForComponent(asm, type, types, seen);
                }
                catch (ReflectionTypeLoadException ex)
                {
                    throw new InvalidOperationException(
                        $"Failed to scan assembly '{asm.GetName().Name}' for [Terun] types.", ex);
                }
            }

            return types;
        }

        /// <summary>
        /// Walks every <c>[TerunService]</c> method declared on <paramref name="hostType"/>
        /// and appends all reachable non-framework, non-canonical Request/Response DTO
        /// types (including nested types, generic definitions + type arguments, base DTO
        /// classes, structs, enums, and <c>[JsonProperty]</c>/<c>[JsonConstructor]</c>
        /// referenced types) formatted using UnityLinker <c>link.xml</c> syntax.
        /// </summary>
        internal static void CollectTerunServiceDtoLinkTypes(
            Type hostType,
            List<(string AsmName, string Ns, string ClassName)> destination,
            HashSet<(string AsmName, string Ns, string ClassName)> seen)
        {
            if (hostType == null || hostType.IsAbstract || destination == null || seen == null)
                return;

            var visitedTypes = new HashSet<Type>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;
            foreach (var method in hostType.GetMethods(flags))
            {
                if (method.IsSpecialName || !method.IsDefined(typeof(TerunServiceAttribute), true))
                    continue;

                var parameters = method.GetParameters();
                if (parameters.Length == 1)
                    CollectDtoLinkTypeGraph(parameters[0].ParameterType, destination, seen, visitedTypes, 0);

                if (method.ReturnType != typeof(void))
                    CollectDtoLinkTypeGraph(method.ReturnType, destination, seen, visitedTypes, 0);
            }
        }

        internal static void ValidateLinkTypeIdentities(
            List<(string AsmName, string Ns, string ClassName)> types)
        {
            foreach (var type in types ?? new List<(string AsmName, string Ns, string ClassName)>())
            {
                if (string.IsNullOrWhiteSpace(type.AsmName))
                {
                    throw new InvalidOperationException(
                        "TERUN623 Error: <unknown>: Terun link.xml assembly name must be non-empty.");
                }

                ValidateLinkTypeIdentity(type.Ns, type.ClassName);
            }
        }

        private static void CollectDtoLinkTypeGraph(
            Type type,
            List<(string AsmName, string Ns, string ClassName)> destination,
            HashSet<(string AsmName, string Ns, string ClassName)> seen,
            HashSet<Type> visitedTypes,
            int depth)
        {
            if (type == null || type == typeof(void) || depth > TerunServiceDtoRules.MaxDepth)
                return;

            var underlying = Nullable.GetUnderlyingType(type);
            if (underlying != null)
            {
                CollectDtoLinkTypeGraph(underlying, destination, seen, visitedTypes, depth + 1);
                return;
            }

            if (type.IsArray)
            {
                CollectDtoLinkTypeGraph(type.GetElementType(), destination, seen, visitedTypes, depth + 1);
                return;
            }

            if (type.IsPointer || type.IsByRef || type.IsGenericParameter || !visitedTypes.Add(type))
                return;

            if (type.IsGenericType)
            {
                foreach (var argument in type.GetGenericArguments())
                    CollectDtoLinkTypeGraph(argument, destination, seen, visitedTypes, depth + 1);
            }

            if (type.IsPrimitive
                || type == typeof(string)
                || type == typeof(decimal)
                || type == typeof(object)
                || type == typeof(ValueType)
                || typeof(Delegate).IsAssignableFrom(type))
                return;

            if (!TryFormatLinkerTypeIdentity(type, out var asmName, out var ns, out var className))
                return;

            var entry = (asmName, ns, className);
            if (seen.Add(entry))
                destination.Add(entry);

            if (type.IsEnum || type.IsInterface)
                return;

            if (type.BaseType != null && type.BaseType != typeof(object) && type.BaseType != typeof(ValueType))
                CollectDtoLinkTypeGraph(type.BaseType, destination, seen, visitedTypes, depth + 1);

            const BindingFlags memberFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (var field in type.GetFields(memberFlags))
            {
                if (field.IsStatic
                    || field.IsLiteral
                    || field.IsDefined(typeof(CompilerGeneratedAttribute), false)
                    || TerunServiceDtoReflectionMembers.IsIgnored(field))
                    continue;

                if (field.IsPublic || HasNewtonsoftAttribute(field, "Newtonsoft.Json.JsonPropertyAttribute"))
                    CollectDtoLinkTypeGraph(field.FieldType, destination, seen, visitedTypes, depth + 1);
            }

            foreach (var property in type.GetProperties(memberFlags))
            {
                if (property.GetIndexParameters().Length != 0
                    || TerunServiceDtoReflectionMembers.IsIgnored(property))
                    continue;

                var hasPublicAccessor = (property.GetMethod != null && property.GetMethod.IsPublic)
                                        || (property.SetMethod != null && property.SetMethod.IsPublic);
                if (hasPublicAccessor || HasNewtonsoftAttribute(property, "Newtonsoft.Json.JsonPropertyAttribute"))
                    CollectDtoLinkTypeGraph(property.PropertyType, destination, seen, visitedTypes, depth + 1);
            }

            foreach (var constructor in type.GetConstructors(memberFlags))
            {
                if (!constructor.IsPublic && !HasNewtonsoftAttribute(constructor, "Newtonsoft.Json.JsonConstructorAttribute"))
                    continue;

                foreach (var parameter in constructor.GetParameters())
                    CollectDtoLinkTypeGraph(parameter.ParameterType, destination, seen, visitedTypes, depth + 1);
            }
        }

        private static bool TryFormatLinkerTypeIdentity(
            Type type,
            out string asmName,
            out string ns,
            out string className)
        {
            asmName = null;
            ns = null;
            className = null;
            if (type == null)
                return false;

            var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
            asmName = definition.Assembly.GetName().Name;
            if (string.IsNullOrEmpty(asmName)
                || TerunCodeGenerator.IsCanonicalLinkerAssembly(asmName)
                || IsFrameworkLinkerAssembly(asmName))
                return false;

            var segments = new Stack<string>();
            var current = definition;
            var outermost = definition;
            while (current != null)
            {
                if (current.Name.IndexOf('<') >= 0 || current.Name.IndexOf('>') >= 0)
                    return false;
                segments.Push(current.Name);
                outermost = current;
                current = current.DeclaringType;
            }

            ns = outermost.Namespace ?? string.Empty;
            className = string.Join("/", segments);
            return !string.IsNullOrEmpty(className);
        }

        private static bool IsFrameworkLinkerAssembly(string assemblyName)
        {
            return string.Equals(assemblyName, "mscorlib", StringComparison.Ordinal)
                   || string.Equals(assemblyName, "netstandard", StringComparison.Ordinal)
                   || string.Equals(assemblyName, "System", StringComparison.Ordinal)
                   || assemblyName.StartsWith("System.", StringComparison.Ordinal)
                   || string.Equals(assemblyName, "Microsoft.CSharp", StringComparison.Ordinal)
                   || string.Equals(assemblyName, "UnityEngine", StringComparison.Ordinal)
                   || assemblyName.StartsWith("UnityEngine.", StringComparison.Ordinal)
                   || string.Equals(assemblyName, "UnityEditor", StringComparison.Ordinal)
                   || assemblyName.StartsWith("UnityEditor.", StringComparison.Ordinal);
        }

        private static bool HasNewtonsoftAttribute(MemberInfo member, string attributeFullName)
        {
            foreach (var attribute in member.GetCustomAttributes(false))
            {
                if (string.Equals(attribute.GetType().FullName, attributeFullName, StringComparison.Ordinal))
                    return true;
            }

            return false;
        }

        private static void ValidateLinkTypeIdentity(string ns, string className)
        {
            var identity = string.IsNullOrEmpty(ns)
                ? className ?? string.Empty
                : ns + "." + (className ?? string.Empty);

            if (!string.IsNullOrEmpty(ns))
            {
                if (ns.Any(char.IsWhiteSpace)
                    || ns.IndexOf('+') >= 0
                    || ns.IndexOf('<') >= 0
                    || ns.IndexOf('>') >= 0)
                {
                    throw CreateInvalidLinkIdentityException(identity, "the link.xml namespace is not representable");
                }

                foreach (var component in ns.Split('.'))
                {
                    if (component.Length == 0)
                        throw CreateInvalidLinkIdentityException(identity, "empty namespace components are not supported");
                }
            }

            if (string.IsNullOrEmpty(className)
                || className.Any(char.IsWhiteSpace)
                || className.IndexOf('+') >= 0
                || className.IndexOf('<') >= 0
                || className.IndexOf('>') >= 0)
            {
                throw CreateInvalidLinkIdentityException(identity, "the link.xml type name is not representable");
            }

            foreach (var segment in className.Split('/'))
            {
                if (segment.Length == 0)
                    throw CreateInvalidLinkIdentityException(identity, "empty nested type segments are not supported");

                var tick = segment.IndexOf('`');
                if (tick >= 0)
                {
                    var arityText = segment.Substring(tick + 1);
                    if (tick == 0
                        || arityText.Length == 0
                        || !arityText.All(char.IsDigit)
                        || !int.TryParse(arityText, out var arity)
                        || arity <= 0)
                    {
                        throw CreateInvalidLinkIdentityException(identity, "generic arity in link.xml type name is invalid");
                    }
                }
            }
        }

        private static InvalidOperationException CreateInvalidLinkIdentityException(string identity, string reason)
            => new InvalidOperationException(
                "TERUN623 Error: " + (identity ?? "<unknown>") + ": Terun link.xml type identity cannot be represented; " + reason + ".");
    }
}
