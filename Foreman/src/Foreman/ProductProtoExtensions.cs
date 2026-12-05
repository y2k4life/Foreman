using Mafi.Core.Products;

namespace Foreman;

internal static class ProductProtoExtensions
{
    /// <summary>The game's placeholder product (green manure "produces" it, unused yield slots hold it).</summary>
    public static bool IsPhantomProduct(this ProductProto product) => product.Id.Value.StartsWith("__PHANTOM__");
}
