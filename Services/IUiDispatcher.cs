namespace VisualPing.Services;

public interface IUiDispatcher
{
    void Invoke(Action callback);
    T Invoke<T>(Func<T> callback);
}
