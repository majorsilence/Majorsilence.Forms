using System.ComponentModel;
using System.Globalization;
using System.Reflection;

namespace System.Windows.Forms.Resources
{
    /// <summary>
    /// The framework's <see cref="System.Resources.ResourceManager"/>, reading images and other objects as this
    /// package's types.
    /// </summary>
    /// <remarks>
    /// A .resx image names <c>System.Drawing.Bitmap, System.Drawing</c>, which the framework's own reader looks for in
    /// System.Drawing.Common: not referenced here, and Windows only where it is. So every form with an icon failed with
    /// FileNotFoundException as it was constructed. The package's build adds a <c>System.Resources.ResourceManager</c>
    /// derived from this to each project that references it (buildTransitive), so existing source and the designer's
    /// Resources class use it as written.
    /// </remarks>
    [EditorBrowsable (EditorBrowsableState.Never)]
    public class ShimResourceManager : System.Resources.ResourceManager
    {
        private readonly Lazy<System.Windows.Forms.ComponentResourceManager> objects;

        /// <summary>Initializes a manager for the resources of a type.</summary>
        public ShimResourceManager (Type resourceSource) : base (resourceSource)
            => objects = new (() => new System.Windows.Forms.ComponentResourceManager (resourceSource));

        /// <summary>Initializes a manager for the resources called <paramref name="baseName"/> in an assembly.</summary>
        public ShimResourceManager (string baseName, Assembly assembly) : base (baseName, assembly)
            => objects = new (() => new System.Windows.Forms.ComponentResourceManager (baseName, assembly));

        /// <summary>Initializes a manager that reads with the given <see cref="System.Resources.ResourceSet"/> type.</summary>
        public ShimResourceManager (string baseName, Assembly assembly, Type? usingResourceSet) : base (baseName, assembly, usingResourceSet)
            => objects = new (() => new System.Windows.Forms.ComponentResourceManager (baseName, assembly));

        /// <inheritdoc/>
        public override object? GetObject (string name) => GetObject (name, null);

        /// <inheritdoc/>
        public override object? GetObject (string name, CultureInfo? culture)
            => ShimResources.Find (objects.Value, name, culture ?? CultureInfo.CurrentUICulture, base.GetObject);
    }

    /// <summary>
    /// The framework's <see cref="System.ComponentModel.ComponentResourceManager"/>, reading images and other objects as
    /// this package's types; see <see cref="ShimResourceManager"/>.
    /// </summary>
    [EditorBrowsable (EditorBrowsableState.Never)]
    public class ShimComponentResourceManager : System.ComponentModel.ComponentResourceManager
    {
        private readonly System.Windows.Forms.ComponentResourceManager objects;

        /// <summary>Initializes a manager for the resources of a type.</summary>
        public ShimComponentResourceManager (Type t) : base (t) => objects = new (t);

        /// <inheritdoc/>
        public override object? GetObject (string name) => GetObject (name, null);

        /// <inheritdoc/>
        public override object? GetObject (string name, CultureInfo? culture)
            => ShimResources.Find (objects, name, culture ?? CultureInfo.CurrentUICulture, base.GetObject);

        /// <inheritdoc/>
        public override void ApplyResources (object value, string objectName, CultureInfo? culture)
            => objects.ApplyResources (value, objectName, culture);
    }

    internal static class ShimResources
    {
        // The framework is asked for what ours did not find, so resources that are missing altogether throw as they
        // always have. An entry it cannot read either (BinaryFormatter data) is null, as ComponentResourceManager says.
        internal static object? Find (System.Windows.Forms.ComponentResourceManager objects, string name, CultureInfo culture,
            Func<string, CultureInfo?, object?> framework)
        {
            if (objects.GetObject (name, culture) is { } found)
                return found;

            try {
                return framework (name, culture);
            } catch (Exception e) when (e is not (System.Resources.MissingManifestResourceException
                or System.Resources.MissingSatelliteAssemblyException or ArgumentNullException)) {
                return null;
            }
        }
    }
}
