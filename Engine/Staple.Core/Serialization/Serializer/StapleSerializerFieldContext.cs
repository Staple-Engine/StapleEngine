using System;
using System.Collections.Generic;
using System.Reflection;

namespace Staple.Internal;

internal sealed class StapleSerializerFieldContext(object instance, object contextData, StapleSerializerContext context)
{
    public object instance = instance;

    public readonly FieldInfo fieldInfo = contextData as FieldInfo;

    public readonly PropertyInfo propertyInfo = contextData as PropertyInfo;

    public readonly StapleSerializerContext context = context;

    public readonly Type FieldType = contextData is FieldInfo field ? field.FieldType :
        contextData is PropertyInfo property ? property.PropertyType :
        null;

    public readonly string Name = contextData is FieldInfo field ? field.Name : contextData is PropertyInfo property ? property.Name : "(unknown)";

    public bool IsValid
    {
        get
        {
            if (fieldInfo != null)
            {
                if (fieldInfo.GetCustomAttribute<Staple.NonSerializedAttribute>() != null ||
                    fieldInfo.GetCustomAttribute<System.NonSerializedAttribute>() != null)
                {
                    return false;
                }

                if (!fieldInfo.IsPublic && fieldInfo.GetCustomAttribute<SerializeFieldAttribute>() == null)
                {
                    return false;
                }

                if (fieldInfo.FieldType.GetCustomAttribute<SerializeInEditorAttribute>() != null && !Platform.IsEditor)
                {
                    return false;
                }

                return StapleSerializer.IsValidType(fieldInfo.FieldType);
            }
            else if (propertyInfo != null)
            {
                var hasSerializeField = propertyInfo.GetCustomAttribute<SerializeFieldAttribute>() != null;

                if (propertyInfo.GetCustomAttribute<Staple.NonSerializedAttribute>() != null ||
                    propertyInfo.GetCustomAttribute<System.NonSerializedAttribute>() != null ||
                    !propertyInfo.CanRead ||
                    !propertyInfo.CanWrite ||
                    propertyInfo.GetIndexParameters().Length != 0 ||
                    propertyInfo.GetMethod is not MethodInfo getMethod ||
                    (!getMethod.IsPublic && !hasSerializeField) ||
                    propertyInfo.SetMethod is not MethodInfo setMethod ||
                    (!setMethod.IsPublic && !hasSerializeField))
                {
                    return false;
                }

                if (propertyInfo.PropertyType.GetCustomAttribute<SerializeInEditorAttribute>() != null && !Platform.IsEditor)
                {
                    return false;
                }

                return StapleSerializer.IsValidType(propertyInfo.PropertyType);
            }

            return false;
        }
    }

    public object GetCustomAttribute(Type type)
    {
        if (fieldInfo != null)
        {
            return fieldInfo.GetCustomAttribute(type);
        }
        else if (propertyInfo != null)
        {
            return propertyInfo.GetCustomAttribute(type);
        }

        return null;
    }

    public T GetCustomAttribute<T>() where T: System.Attribute
    {
        if(fieldInfo != null)
        {
            return fieldInfo.GetCustomAttribute<T>();
        }
        else if(propertyInfo != null)
        {
            return propertyInfo.GetCustomAttribute<T>();
        }

        return null;
    }

    public object GetValue() => GetValue(instance);

    public object GetValue(object target)
    {
        if (fieldInfo != null)
        {
            return fieldInfo.GetValue(target);
        }
        else if (propertyInfo != null)
        {
            return propertyInfo.GetValue(target);
        }

        return null;
    }

    public void SetValue(string type, object value, bool encoded, SerializeOptimizedAttribute.OptionFlags flags)
    {
        if(fieldInfo != null)
        {
            context.setField(fieldInfo, type, value, encoded, flags);
        }
        else if(propertyInfo != null)
        {
            context.setProperty(propertyInfo, type, value, encoded, flags);
        }
    }
}
