namespace Ouroboros.Backoffice.Infrastructure;

// Resultado de uma chamada ao gateway: o valor em caso de sucesso ou o problema a mostrar.
internal sealed class GatewayResult<T>
{
    private GatewayResult(T? value, GatewayProblem? problem)
    {
        Value = value;
        Problem = problem;
    }

    public T? Value { get; }

    public GatewayProblem? Problem { get; }

    public static GatewayResult<T> Success(T value) => new(value, null);

    public static GatewayResult<T> Failure(GatewayProblem problem) => new(default, problem);
}
