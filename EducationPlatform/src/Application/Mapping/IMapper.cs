namespace Application.Mapping
{
    /// <summary>
    /// Maps an entity (or a list of them) to its DTO. Handlers depend on this small interface so their tests can
    /// stub it; the implementation only forwards to the compile-time generated <see cref="ApplicationMapper"/>.
    /// </summary>
    public interface IMapper
    {
        TDestination Map<TDestination>(object source);
    }
}
