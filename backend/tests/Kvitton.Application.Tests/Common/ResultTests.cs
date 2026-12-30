using Kvitton.Application.Common;

namespace Kvitton.Application.Tests.Common;

public class ResultTests
{
    private static readonly Error NotFound = Error.From("receipt.not_found");
    private static readonly Error InvalidState = Error.From("receipt.invalid_state");

    [Fact]
    public void A_success_succeeded()
    {
        var result = Result.Success();

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
    }

    [Fact]
    public void A_failure_carries_its_reason()
    {
        var result = Result.Failure(NotFound);

        Assert.True(result.IsFailure);
        Assert.False(result.IsSuccess);
        Assert.Equal(NotFound, result.Error);
    }

    [Fact]
    public void A_success_has_no_reason_to_read()
    {
        Assert.Throws<InvalidOperationException>(() => Result.Success().Error);
    }

    [Fact]
    public void A_failure_needs_a_reason()
    {
        Assert.Throws<ArgumentNullException>(() => Result.Failure(null!));
    }

    [Fact]
    public void An_error_is_a_failure_without_being_told_so()
    {
        Result result = NotFound;

        Assert.True(result.IsFailure);
        Assert.Equal(NotFound, result.Error);
    }

    [Fact]
    public void Matching_runs_the_branch_that_happened()
    {
        Assert.Equal("ok", Result.Success().Match(() => "ok", error => error.Code));
        Assert.Equal(
            "receipt.not_found",
            Result.Failure(NotFound).Match(() => "ok", error => error.Code));
    }

    [Fact]
    public void Results_of_the_same_outcome_are_equal()
    {
        Assert.Equal(Result.Success(), Result.Success());
        Assert.Equal(Result.Failure(NotFound), Result.Failure(NotFound));
        Assert.NotEqual(Result.Failure(NotFound), Result.Failure(InvalidState));
        Assert.NotEqual(Result.Success(), Result.Failure(NotFound));
    }

    [Fact]
    public void A_result_prints_without_throwing()
    {
        Assert.Equal("Success", Result.Success().ToString());
        Assert.Equal("Failure(receipt.not_found)", Result.Failure(NotFound).ToString());
    }

    [Fact]
    public void A_success_carries_its_value()
    {
        var result = Result<int>.Success(42);

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);
    }

    [Fact]
    public void A_failed_result_has_no_value_to_read()
    {
        var result = Result<int>.Failure(NotFound);

        var failure = Assert.Throws<InvalidOperationException>(() => result.Value);

        Assert.Contains("receipt.not_found", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_valued_success_has_no_reason_to_read()
    {
        Assert.Throws<InvalidOperationException>(() => Result<int>.Success(1).Error);
    }

    [Fact]
    public void A_valued_failure_carries_its_reason()
    {
        var result = Result<string>.Failure(InvalidState);

        Assert.True(result.IsFailure);
        Assert.Equal(InvalidState, result.Error);
    }

    [Fact]
    public void A_success_holding_nothing_is_refused()
    {
        Assert.Throws<ArgumentNullException>(() => Result<string>.Success(null!));
    }

    [Fact]
    public void A_value_is_a_success_without_being_told_so()
    {
        Result<string> result = "SEK";

        Assert.True(result.IsSuccess);
        Assert.Equal("SEK", result.Value);
    }

    [Fact]
    public void An_error_is_a_valued_failure_without_being_told_so()
    {
        Result<string> result = NotFound;

        Assert.True(result.IsFailure);
        Assert.Equal(NotFound, result.Error);
    }

    [Fact]
    public void Matching_a_valued_result_runs_the_branch_that_happened()
    {
        Assert.Equal(
            "42",
            Result<int>.Success(42).Match(value => value.ToString(), error => error.Code));
        Assert.Equal(
            "receipt.not_found",
            Result<int>.Failure(NotFound).Match(value => value.ToString(), error => error.Code));
    }

    [Fact]
    public void Valued_results_of_the_same_outcome_are_equal()
    {
        Assert.Equal(Result<int>.Success(1), Result<int>.Success(1));
        Assert.NotEqual(Result<int>.Success(1), Result<int>.Success(2));
        Assert.Equal(Result<int>.Failure(NotFound), Result<int>.Failure(NotFound));
        Assert.NotEqual(Result<int>.Success(1), Result<int>.Failure(NotFound));
    }

    [Fact]
    public void A_valued_result_prints_without_throwing()
    {
        Assert.Equal("Success(42)", Result<int>.Success(42).ToString());
        Assert.Equal("Failure(receipt.not_found)", Result<int>.Failure(NotFound).ToString());
    }

    [Fact]
    public void A_null_branch_is_refused_rather_than_run()
    {
        Assert.Throws<ArgumentNullException>(() => Result.Success().Match(null!, _ => 0));
        Assert.Throws<ArgumentNullException>(() => Result.Success().Match(() => 0, null!));
        Assert.Throws<ArgumentNullException>(() => Result<int>.Success(1).Match(null!, _ => 0));
        Assert.Throws<ArgumentNullException>(() => Result<int>.Success(1).Match(_ => 0, null!));
    }
}
