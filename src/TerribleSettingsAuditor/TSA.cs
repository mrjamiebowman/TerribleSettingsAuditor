using Microsoft.Extensions.Logging;
using System.Collections;
using System.Diagnostics;
using System.Reflection;
using TerribleSettingsAuditor.Abstractions;
using TerribleSettingsAuditor.Configuration;
using TerribleSettingsAuditor.Helpers;
using TerribleSettingsAuditor.Interfaces;
using TerribleSettingsAuditor.Models;

namespace TerribleSettingsAuditor;

public class TSA : ITSA
{
    // logger
    private ILogger<TSA> _logger;

    private ITsaConfigValidator _tsaValidator;

    // configuration
    private readonly TsaConfiguration _tsaConfiguration;

    public TSA(ILogger<TSA> logger, ITsaConfigValidator tsaValidator, TsaConfiguration tsaConfiguration)
    {
        _logger = logger;
        _tsaValidator = tsaValidator;
        _tsaConfiguration = tsaConfiguration;
    }

    public async Task<ScreeningReport> ScreenAsync(IServiceProvider serviceProvider, ScreeningOptions? screeningOptions, CancellationToken cancellationToken = default)
    {
        // result
        var screeningReport = new ScreeningReport();

        bool pass = true;

        // metrics: duration of this screening
        var stopwatch = Stopwatch.StartNew();

        // default screening settings
        if (screeningOptions == null)
        {
            screeningOptions = new ScreeningOptions();
        }

        // configurations
        List<ConfigurationEntry> configurations = new List<ConfigurationEntry>();

        // assemblies
        configurations = await GetConfigurationsAsync(serviceProvider, screeningOptions.Assemblies, cancellationToken);

        // process configurations
        foreach (var configKey in configurations)
        {
            /**************************************************/
            /*             carry-on (configuration)           */
            /**************************************************/

            bool configPass = true;

            var luggage = new ConfigurationReport()
            {
                Name = configKey.ClassName,
                Namespace = configKey.Namespace
            };

            // resolve config class
            var config = ConfigResolver.ResolveConfig(serviceProvider, configKey.Type);

            // not found
            if (config == null)
            {
                throw new ArgumentNullException("Configuration class not found.");
            }

            var configType = config?.GetType();

            // luggage
            var carryOnAttr = configType.GetCustomAttribute<LuggageAttribute>();

            // a fresh instance gives us the property initializer defaults (null if there's no parameterless ctor)
            object? defaultInstance = CreateDefaultInstance(configType);

            /**************************************************/
            /*                   validation                   */
            /**************************************************/

            if (configType != null && !AuditProperties(config!, configType, defaultInstance, prefix: "", luggage.Properties, depth: 0))
            {
                pass = false;
                configPass = false;
            }

            // map
            luggage.Order = carryOnAttr?.Order;
            luggage.Pinned = carryOnAttr?.Pinned ?? false;
            luggage.Passed = configPass;

            // configuration
            screeningReport.Configuration.Add(luggage);
        }

        // pass or fail
        screeningReport.Pass = pass;

        // metrics: screenings, duration, settings total/failed per section (counts only, never values)
        stopwatch.Stop();
        OTel.RecordScreening(screeningReport, stopwatch.Elapsed);

        return screeningReport;
    }

    /// <summary>
    ///  Audits every public property on <paramref name="instance"/> and adds a row per setting.
    ///  Sub-class properties (nested sections, e.g. Email:Smtp) don't get a row of their own;
    ///  their properties are audited instead, named with a "Parent:Child" prefix.
    /// </summary>
    /// <returns>True if every property passed.</returns>
    private bool AuditProperties(object instance, Type type, object? defaultInstance, string prefix, List<ConfigurationPropertyReport> properties, int depth)
    {
        bool allPassed = true;

        foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!prop.CanRead || prop.GetIndexParameters().Length > 0)
            {
                continue;
            }

            string name = prefix + prop.Name;

            /**************************************************/
            /*            sub-class (nested section)          */
            /**************************************************/

            if (IsSubClass(prop.PropertyType))
            {
                object? child = prop.GetValue(instance);

                if (child != null && depth < MaxNestingDepth)
                {
                    object? childDefault = defaultInstance == null ? null : SafeGetValue(prop, defaultInstance);
                    childDefault ??= CreateDefaultInstance(child.GetType());

                    if (!AuditProperties(child, child.GetType(), childDefault, name + ":", properties, depth + 1))
                    {
                        allPassed = false;
                    }

                    continue;
                }

                // missing sub-class: only report it if validation fails (e.g. [Required]), otherwise leave it off
                var childResult = PropertyValidator.ValidateProperty(instance, prop.Name);
                if (childResult.Any())
                {
                    allPassed = false;
                    properties.Add(new ConfigurationPropertyReport()
                    {
                        BaggageItem = prop.GetCustomAttribute<LuggageItemAttribute>() != null,
                        Name = name,
                        Description = prop.GetCustomAttribute<LuggageItemAttribute>()?.Description ?? String.Empty,
                        Pass = false,
                        Message = string.Join(", ", childResult.Select(r => r.ErrorMessage).Where(m => !string.IsNullOrWhiteSpace(m))),
                        Required = PropertyValidator.IsRequired(prop)
                    });
                }

                continue;
            }

            /**************************************************/
            /*          baggage item (property check)         */
            /**************************************************/

            var baggageAttr = prop.GetCustomAttribute<LuggageItemAttribute>();
            var baggageAttrConnectionString = prop.GetCustomAttribute<LuggageItemConnectionStringAttribute>();

            /**************************************************/
            /*                  validation                    */
            /**************************************************/

            // validate
            var result = PropertyValidator.ValidateProperty(instance, prop.Name);

            bool passed = false;

            if (!result.Any())
            {
                passed = true;
            }
            else
            {
                allPassed = false;
            }

            // message
            string message = string.Join(", ",
                result
                    .Select(r => r.ErrorMessage)
                    .Where(m => !string.IsNullOrWhiteSpace(m)));

            // required
            var required = PropertyValidator.IsRequired(prop) ? true : false;

            // secret
            bool isSecret = baggageAttr?.Secret ?? false;

            // expose value
            bool expose = false;
            string exposeValue = "";

            // warning
            if (isSecret == true && baggageAttr?.Expose == ExposeMethod.Full)
            {
                _logger.LogWarning("Property {PropertyName} in {ClassName} is marked as Secret but has an Expose method set to {ExposeMethod}. Secrets should not be exposed. Please review the configuration.", prop.Name, type.Name, baggageAttr.Expose);
            }

            // we don't allow secrets to be fully exposed. This is a safety measure to prevent accidental exposure of sensitive information.
            if (isSecret == false && baggageAttr?.Expose == ExposeMethod.Full)
            {
                // expose: full
                object? rawValue = prop.GetValue(instance);
                exposeValue = MaskingHelper.Truncate(FormatValue(rawValue), _tsaConfiguration.MaxFullValueLength);
                expose = true;
            }
            else if (baggageAttr?.Expose == ExposeMethod.Padded) 
            {
                // expose: padded
                int? left = baggageAttr.ShowLeft;
                int? right = baggageAttr.ShowRight;

                object? rawValue = prop.GetValue(instance);
                string? val = rawValue?.ToString();

                if (isSecret == true) 
                {
                    // limit "****" in padding.
                    exposeValue = MaskingHelper.MaskMiddleWithLimits(val, left, right, '*', _tsaConfiguration.MaxMaskedValueLength);
                } else
                {
                    exposeValue = MaskingHelper.MaskMiddle(val, left, right, '*', _tsaConfiguration.MaxMaskedValueLength);
                }
                
                expose = true;
            }

            // default value from the property initializer (never for secrets).
            // the options binder leaves a property at its initializer value when the key is missing,
            // so "unset" shows up either as empty or as equal to the default.
            string? defaultValue = isSecret ? null : GetInitializerValue(prop, defaultInstance);
            string currentValue = FormatValue(prop.GetValue(instance));
            bool usingDefault = defaultValue != null && (string.IsNullOrWhiteSpace(currentValue) || currentValue == defaultValue);

            // baggage item
            var baggageItem = new ConfigurationPropertyReport()
            {
                BaggageItem = baggageAttr != null ? true : false,
                Name = name,
                Description = baggageAttr?.Description ?? String.Empty,
                Pass = passed,
                Message = message,
                Required = required,
                Secret = isSecret,
                Expose = expose,
                ExposeValue = exposeValue,
                DefaultValue = defaultValue,
                UsingDefault = usingDefault
            };

            // baggage item
            properties.Add(baggageItem);
        }

        return allPassed;
    }

    private const int MaxNestingDepth = 8;

    /// <summary>
    ///  A nested configuration section: a class that isn't a string, collection or other simple value.
    /// </summary>
    private static bool IsSubClass(Type type) =>
        type.IsClass
        && type != typeof(string)
        && type != typeof(Uri)
        && type != typeof(Type)
        && !typeof(IEnumerable).IsAssignableFrom(type)
        && !typeof(Delegate).IsAssignableFrom(type);

    private static object? SafeGetValue(PropertyInfo prop, object instance)
    {
        try
        {
            return prop.GetValue(instance);
        }
        catch
        {
            return null;
        }
    }

    private static object? CreateDefaultInstance(Type? type)
    {
        if (type == null || type.IsAbstract || type.GetConstructor(Type.EmptyTypes) == null)
        {
            return null;
        }

        try
        {
            return Activator.CreateInstance(type);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    ///  The property's initializer value (e.g. <c>= true</c>), read from a fresh instance. Null when there isn't one.
    /// </summary>
    private static string? GetInitializerValue(PropertyInfo prop, object? defaultInstance)
    {
        if (defaultInstance != null && prop.GetIndexParameters().Length == 0)
        {
            try
            {
                var initializerValue = prop.GetValue(defaultInstance);
                if (HasValue(initializerValue))
                {
                    return FormatValue(initializerValue);
                }
            }
            catch
            {
                // ignore getters that throw on an unbound instance
            }
        }

        return null;
    }

    private static bool HasValue(object? value) => value switch
    {
        null => false,
        string s => !string.IsNullOrWhiteSpace(s),
        IEnumerable e => e.Cast<object?>().Any(),
        _ => true
    };

    private static string FormatValue(object? value) => value switch
    {
        null => string.Empty,
        string s => s,
        IDictionary d => string.Join(", ", d.Keys.Cast<object?>().Select(k => $"{k}={d[k!]}")),
        IEnumerable e => string.Join(", ", e.Cast<object?>().Select(i => i?.ToString() ?? "")),
        _ => value.ToString() ?? string.Empty
    };

    public async Task<ScreeningReport> ValidateAsync(IServiceProvider serviceProvider, ScreeningOptions? screeningOptions, CancellationToken cancellationToken = default)
    {
        // result
        var screeningReport = new ScreeningReport();

        // default screening settings
        if (screeningOptions == null)
        {
            screeningOptions = new ScreeningOptions();
        }

        // configurations
        List<ConfigurationEntry> configurations = new List<ConfigurationEntry>();

        foreach (var assembly in screeningOptions.Assemblies)
        {
            _logger.LogDebug("Loaded Assembly: {assembly}", assembly.FullName);
        }

        // assemblies
        configurations = await GetConfigurationsAsync(serviceProvider, screeningOptions.Assemblies, cancellationToken);

        // process configurations
        foreach (var config in configurations)
        {
            // validate

            // append
        }

        return screeningReport;
    }

    #region private methods

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t != null)!;
        }
    }

    public Task<List<ConfigurationEntry>> GetConfigurationsAsync(IServiceProvider serviceProvider, Assembly[] assemblies, CancellationToken cancellationToken = default)
    {
        var configurationEntries = new List<ConfigurationEntry>();

        if (assemblies is null)
        {
            return Task.FromResult(configurationEntries);
        }

        foreach (var assembly in assemblies)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            // load types
            var typesWithAttribute = GetLoadableTypes(assembly)
                                        .Where(t => t.IsClass && t.GetCustomAttribute<LuggageAttribute>() != null)
                                        .ToList();

            foreach (var type in typesWithAttribute)
            {
                // You can extract property info, values, metadata, etc., from these types
                var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);

                var configEntry = new ConfigurationEntry()
                { 
                    Assembly = assembly.FullName,
                    Namespace = type.Namespace,
                    ClassName = type.Name!,
                    Type = type
                };

                foreach (var prop in properties)
                {
                    // You can adjust this to match your ConfigurationEntry needs
                    configEntry.Properties.Add(new ConfigurationProperty
                    {
                        PropertyName = prop.Name,
                        PropertyType = prop.PropertyType.FullName!
                    });
                }

                configurationEntries.Add(configEntry);
            }
        }

        return Task.FromResult(configurationEntries);
    }

    #endregion

    //public async Task<ScreeningReport> ScreenAsync(IServiceProvider serviceProvider, Assembly[] assemblies, Action<ScreeningSettings>? SsreeningSettingsAction = null, CancellationToken cancellationToken = default)
    //{
    //    // result
    //    var screeningReport = new ScreeningReport();

    //    bool pass = true;

    //    // default screening settings
    //    ScreeningSettings screeningSettings = new ScreeningSettings();

    //    if (SsreeningSettingsAction != null)
    //    {
    //        SsreeningSettingsAction.Invoke(screeningSettings);
    //    }

    //    // configurations
    //    List<ConfigurationEntry> configurations = new List<ConfigurationEntry>();

    //    //// validate
    //    //var configReport = await _tsaValidator.ValidateAsync();

    //    //var test = "";

    //    // assemblies
    //    configurations = await GetConfigurationsAsync(serviceProvider, assemblies, cancellationToken);

    //    // process configurations
    //    foreach (var configKey in configurations)
    //    {
    //        /**************************************************/
    //        /*             carry-on (configuration)           */
    //        /**************************************************/

    //        bool configPass = true;

    //        var carryOn = new ConfigurationReport()
    //        {
    //            Name = configKey.ClassName,
    //            Namespace = configKey.Namespace
    //        };

    //        // resolve config class
    //        var config = ConfigResolver.ResolveConfig(serviceProvider, configKey.Type);

    //        // not found
    //        if (config == null)
    //        {
    //            throw new ArgumentNullException("Configuration class not found.");
    //        }

    //        var configType = config?.GetType();

    //        // carry-on
    //        var carryOnAttr = configType.GetCustomAttribute<LuggageAttribute>();

    //        // properties
    //        var properties = configType.GetProperties(BindingFlags.Public | BindingFlags.Instance);

    //        /**************************************************/
    //        /*                   validation                   */
    //        /**************************************************/

    //        foreach (var prop in properties)
    //        {
    //            /**************************************************/
    //            /*          baggage item (property check)         */
    //            /**************************************************/

    //            var baggageAttr = prop.GetCustomAttribute<LuggageItemAttribute>();
    //            var baggageAttrConnectionString = prop.GetCustomAttribute<LuggageItemConnectionStringAttribute>();

    //            /**************************************************/
    //            /*                  validation                    */
    //            /**************************************************/

    //            // validate
    //            var result = PropertyValidator.ValidateProperty(config, prop.Name);

    //            bool passed = false;

    //            if (!result.Any())
    //            {
    //                passed = true;
    //            }
    //            else
    //            {
    //                pass = false;
    //                configPass = false;
    //            }

    //            // message
    //            string message = string.Join(
    //                ", ",
    //                result
    //                    .Select(r => r.ErrorMessage)
    //                    .Where(m => !string.IsNullOrWhiteSpace(m)));

    //            // required
    //            var required = PropertyValidator.IsRequired(prop) ? true : false;

    //            // baggage item
    //            var baggageItem = new ConfigurationPropertyReport()
    //            {
    //                BaggageItem = baggageAttr != null ? true : false,
    //                Name = prop.Name,
    //                Description = baggageAttr?.Description ?? String.Empty,
    //                Pass = passed,
    //                Message = message,
    //                Required = required
    //            };

    //            // baggage item
    //            carryOn.Properties.Add(baggageItem);
    //        }

    //        // pass or fail
    //        carryOn.Passed = configPass;

    //        // configuration
    //        screeningReport.Configuration.Add(carryOn);
    //    }

    //    // pass or fail
    //    screeningReport.Pass = pass;

    //    return screeningReport;
    //}
}
