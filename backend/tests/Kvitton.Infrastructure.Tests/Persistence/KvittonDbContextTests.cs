using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class KvittonDbContextTests
{
    private static IModel BuildModel()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        using var context = new KvittonDbContext(options);
        return context.Model;
    }

    [Fact]
    public void The_seven_identity_tables_are_mapped_under_the_names_the_spec_lists()
    {
        var model = BuildModel();

        Assert.Equal("Users", model.FindEntityType(typeof(ApplicationUser))!.GetTableName());
        Assert.Equal("Roles", model.FindEntityType(typeof(ApplicationRole))!.GetTableName());
        Assert.Equal("UserRoles", model.FindEntityType(typeof(IdentityUserRole<Guid>))!.GetTableName());
        Assert.Equal("UserClaims", model.FindEntityType(typeof(IdentityUserClaim<Guid>))!.GetTableName());
        Assert.Equal("UserLogins", model.FindEntityType(typeof(IdentityUserLogin<Guid>))!.GetTableName());
        Assert.Equal("UserTokens", model.FindEntityType(typeof(IdentityUserToken<Guid>))!.GetTableName());
        Assert.Equal("RoleClaims", model.FindEntityType(typeof(IdentityRoleClaim<Guid>))!.GetTableName());
    }

    [Fact]
    public void User_and_role_keys_are_uniqueidentifier_columns()
    {
        var model = BuildModel();

        Assert.Equal("uniqueidentifier", model.FindEntityType(typeof(ApplicationUser))!.FindProperty("Id")!.GetColumnType());
        Assert.Equal("uniqueidentifier", model.FindEntityType(typeof(ApplicationRole))!.FindProperty("Id")!.GetColumnType());
        Assert.Equal("uniqueidentifier", model.FindEntityType(typeof(IdentityUserRole<Guid>))!.FindProperty("UserId")!.GetColumnType());
    }

    [Fact]
    public void The_context_maps_the_kvitton_identity_types_and_not_the_framework_defaults()
    {
        var model = BuildModel();

        Assert.NotNull(model.FindEntityType(typeof(ApplicationUser)));
        Assert.NotNull(model.FindEntityType(typeof(ApplicationRole)));
        Assert.Null(model.FindEntityType(typeof(IdentityUser<Guid>)));
        Assert.Null(model.FindEntityType(typeof(IdentityRole<Guid>)));
    }
}
