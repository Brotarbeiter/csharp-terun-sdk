using System;

namespace Terun.Foxglove.Publishing.MessagePack
{
    [AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
    public sealed class ComponentMessagePackIgnoreAttribute : Attribute { }
}
