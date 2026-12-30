namespace Kvitton.Application.Identity;

public static class KvittonRoles
{
    public const string User = "User";

    public const string Admin = "Admin";

    public static IReadOnlyList<string> All { get; } = [User, Admin];
}
