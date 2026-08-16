using Mapster;
using ShopSphere.Application.Dtos;
using ShopSphere.Web.ViewModels;

namespace ShopSphere.Web.Mapping;

public static class MapsterConfig
{
    public static void Configure()
    {
        TypeAdapterConfig<ProductDto, ProductViewModel>.NewConfig();
    }
}
