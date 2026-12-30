namespace Kvitton.Application.Common;

public interface IFailable<TSelf>
    where TSelf : IFailable<TSelf>
{
    public static abstract TSelf Failure(Error error);
}
