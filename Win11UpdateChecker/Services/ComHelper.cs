using System.Collections;
using System.Reflection;

namespace Win11UpdateChecker.Services;

/// <summary>
/// Safe reflection-based COM/IDispatch and SWbemObject helpers.
/// Prevents silent C# dynamic RuntimeBinder failures on indexed COM properties like IUpdateCollection.Item[i]
/// and nullable WMI SWbemObject properties.
/// </summary>
public static class ComHelper
{
    public static object? GetProp(object? comObj, string propertyName)
    {
        if (comObj is null) return null;
        try
        {
            return comObj.GetType().InvokeMember(
                propertyName,
                BindingFlags.GetProperty,
                null,
                comObj,
                null);
        }
        catch
        {
            return null;
        }
    }

    public static void SetProp(object? comObj, string propertyName, object? value)
    {
        if (comObj is null) return;
        try
        {
            comObj.GetType().InvokeMember(
                propertyName,
                BindingFlags.SetProperty,
                null,
                comObj,
                new[] { value });
        }
        catch
        {
            // Ignore unsupported property
        }
    }

    public static object? Invoke(object? comObj, string methodName, params object?[] args)
    {
        if (comObj is null) return null;
        return comObj.GetType().InvokeMember(
            methodName,
            BindingFlags.InvokeMethod,
            null,
            comObj,
            args);
    }

    public static object? GetIndexedItem(object? comCollection, int index)
    {
        if (comCollection is null) return null;
        try
        {
            return comCollection.GetType().InvokeMember(
                "Item",
                BindingFlags.GetProperty,
                null,
                comCollection,
                new object[] { index });
        }
        catch
        {
            try
            {
                return comCollection.GetType().InvokeMember(
                    "Item",
                    BindingFlags.InvokeMethod,
                    null,
                    comCollection,
                    new object[] { index });
            }
            catch
            {
                return null;
            }
        }
    }

    public static List<object> EnumerateCollection(object? comCollection)
    {
        var items = new List<object>();
        if (comCollection is null) return items;

        // 1. Try Count + indexed Item[i] first (most reliable for WUA IUpdateCollection, IStringCollection, ICategoryCollection)
        var countObj = GetProp(comCollection, "Count");
        if (countObj is not null)
        {
            try
            {
                int count = Convert.ToInt32(countObj);
                for (int i = 0; i < count; i++)
                {
                    var item = GetIndexedItem(comCollection, i);
                    if (item is not null)
                        items.Add(item);
                }
                if (items.Count > 0 || count == 0)
                    return items;
            }
            catch { }
        }

        // 2. Fallback to IEnumerable (standard for WMI SWbemObjectSet)
        if (comCollection is IEnumerable enumerable)
        {
            foreach (var item in enumerable)
            {
                if (item is not null)
                    items.Add(item);
            }
        }

        return items;
    }

    public static object? GetWmiProperty(object? swbemObj, string propertyName)
    {
        if (swbemObj is null) return null;
        try
        {
            var props = GetProp(swbemObj, "Properties_");
            if (props is null) return GetProp(swbemObj, propertyName);

            var propItem = props.GetType().InvokeMember(
                "Item",
                BindingFlags.InvokeMethod | BindingFlags.GetProperty,
                null,
                props,
                new object[] { propertyName });

            var val = GetProp(propItem, "Value");
            return val is DBNull ? null : val;
        }
        catch
        {
            return GetProp(swbemObj, propertyName);
        }
    }

    public static string GetWmiString(object? swbemObj, string propertyName)
    {
        var val = GetWmiProperty(swbemObj, propertyName);
        if (val is null) return string.Empty;
        if (val is Array arr && arr.Length > 0)
            return arr.GetValue(0)?.ToString()?.Trim() ?? string.Empty;
        return val.ToString()?.Trim() ?? string.Empty;
    }

    public static string GetString(object? comObj, string propertyName)
    {
        var val = GetProp(comObj, propertyName);
        return val?.ToString()?.Trim() ?? string.Empty;
    }
}
