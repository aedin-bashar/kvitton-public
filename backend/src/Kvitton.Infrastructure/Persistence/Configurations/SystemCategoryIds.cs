using Kvitton.Domain.Categories;

namespace Kvitton.Infrastructure.Persistence.Configurations;

internal static class SystemCategoryIds
{
    internal static readonly Guid Livsmedel = new("79e69a51-34c5-4d30-9fef-0240a5a68501");
    internal static readonly Guid RestaurangCafe = new("cd8a7db3-0298-477f-8b8e-89fff02944f9");
    internal static readonly Guid Drivmedel = new("12682d21-8e2e-4d09-8128-66696858fc87");
    internal static readonly Guid TransportResor = new("ff964e6a-d719-4d74-ae42-23dad2327bf5");
    internal static readonly Guid KladerSkor = new("aa919759-e19f-4c9a-b18d-b2da98bf5123");
    internal static readonly Guid HemInredning = new("22f2bb18-b5f6-450d-ba7d-99fc5b005359");
    internal static readonly Guid Elektronik = new("d6523c59-ee5f-452e-ab34-fd421002105c");
    internal static readonly Guid HalsaApotek = new("f2114626-abc8-45a9-914b-15f51f270e54");
    internal static readonly Guid Skonhet = new("7d52a134-ec24-4b80-9159-ef187f66dca6");
    internal static readonly Guid FritidNoje = new("fdc09ea6-e7ab-40c8-9af6-daa3715fff78");
    internal static readonly Guid Barn = new("48bb0ecd-f766-4b87-bd71-fe212e9b3d07");
    internal static readonly Guid Husdjur = new("e11d0746-58a6-47da-831c-d94979fd1800");
    internal static readonly Guid ByggTradgard = new("201ce9bb-70af-49e6-b2f0-b26dcdddd746");
    internal static readonly Guid Prenumerationer = new("84397d1f-80c4-4c35-a8eb-f74c966346f6");
    internal static readonly Guid KontorForetag = new("541fedc8-6d39-4be6-be52-185dae595919");
    internal static readonly Guid Ovrigt = Category.FallbackId.Value;
}
