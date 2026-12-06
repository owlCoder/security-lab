namespace Platform.Assignments.Domain.Results;

// ASN-04 / ASN-06 TIM 15 (member 5): Result Pattern at the module boundary.
// Team 15 code never throws for an outcome; every outcome is a Result value.
// A library (Npgsql, System.Text.Json, logging) or a module of another team can still fail by throwing.
// This is the ONLY place where such a failure is caught, and it becomes a Result value at once, so nothing
// above it handles exceptions. Cancellation of the request (OperationCanceledException) is not a failure of
// the call and is not turned into a value.
public enum ExternalCallError
{
    /// <summary>The library or the other module could not answer (database down, broken sink, invalid input).</summary>
    Unavailable = 1
}

public static class ExternalCall
{
    public static async ValueTask<Result<T, ExternalCallError>> RunAsync<T>(Func<ValueTask<T>> call)
    {
        try
        {
            return Result<T, ExternalCallError>.Ok(await call());
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Result<T, ExternalCallError>.Fail(ExternalCallError.Unavailable);
        }
    }

    public static Result<T, ExternalCallError> Run<T>(Func<T> call)
    {
        try
        {
            return Result<T, ExternalCallError>.Ok(call());
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Result<T, ExternalCallError>.Fail(ExternalCallError.Unavailable);
        }
    }
}
