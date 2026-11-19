namespace Shop.ArchitectureTests;

internal static class ShopNamespaces
{
    public static string Modules { get; } =
        $@"^Shop\.({string.Join("|", ArchitectureModel.Modules)})(\..*)?$";

    public static string Domains { get; } =
        $@"^Shop\.({string.Join("|", ArchitectureModel.Modules)})\.Domain(\..*)?$";
}
