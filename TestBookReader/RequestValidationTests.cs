using System.ComponentModel.DataAnnotations;
using BookReader.Recuests.Admin;
using BookReader.Recuests.Auth;
using BookReader.Requests.Books;
using BookReader.Requests.Comments;
using BookReader.Requests.Genres;
using BookReader.Requests.Users;

namespace TestBookReader;

public class RequestValidationTests
{
    [Fact]
    public void RegisterRequest_LimitsDisplayNameTo128Characters()
    {
        Assert.Single(Validate(new RegisterRequest
        {
            Email = "reader@example.com",
            Password = "password123",
            DisplayName = new string('a', 129)
        }));

        Assert.Empty(Validate(new RegisterRequest
        {
            Email = "reader@example.com",
            Password = "password123",
            DisplayName = new string('a', 128)
        }));
    }

    [Fact]
    public void RegisterRequest_RejectsInvalidEmailAndShortPassword()
    {
        var errors = Validate(new RegisterRequest
        {
            Email = "not-an-email",
            Password = "1234567",
            DisplayName = "Reader"
        });

        Assert.Equal(2, errors.Count);
    }

    [Theory]
    [InlineData("1234567", false)]
    [InlineData("12345678", true)]
    public void RegisterRequest_EnforcesEightCharacterMinimum(string password, bool isValid)
    {
        var request = new RegisterRequest
        {
            Email = "reader@example.com",
            Password = password,
            DisplayName = "Reader"
        };

        Assert.Equal(isValid, Validate(request).Count == 0);
    }

    [Fact]
    public void LoginRequest_RequiresValidEmailAndPassword()
    {
        var errors = Validate(new LoginRequest { Email = "", Password = "" });

        Assert.Equal(2, errors.Count);
    }

    [Fact]
    public void RefreshTokenRequest_RequiresToken()
    {
        Assert.Single(Validate(new RefreshTokenRequest { RefreshToken = "" }));
    }

    [Fact]
    public void BookWriteRequest_ValidatesRequiredFieldsTitleLengthAndYear()
    {
        var missingFields = Validate(new BookWriteRequest { Title = "", Description = "", PublishYear = 0 });
        var tooLongTitle = Validate(new BookWriteRequest
        {
            Title = new string('a', 301),
            Description = "Description",
            PublishYear = 2024
        });
        var invalidYear = Validate(new BookWriteRequest
        {
            Title = "Book",
            Description = "Description",
            PublishYear = 10000
        });

        Assert.Equal(3, missingFields.Count);
        Assert.Single(tooLongTitle);
        Assert.Single(invalidYear);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void RateBookRequest_RejectsScoreOutsideOneToFive(int score)
    {
        Assert.Single(Validate(new RateBookRequest { Score = score }));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void RateBookRequest_AcceptsScoreBoundaries(int score)
    {
        Assert.Empty(Validate(new RateBookRequest { Score = score }));
    }

    [Fact]
    public void CreateCommentRequest_RequiresTextAndLimitsLength()
    {
        Assert.Single(Validate(new CreateCommentRequest { Text = "" }));
        Assert.Single(Validate(new CreateCommentRequest { Text = new string('a', 10001) }));
        Assert.Empty(Validate(new CreateCommentRequest { Text = new string('a', 10000) }));
    }

    [Fact]
    public void GenreWriteRequest_RequiresNameAndLimitsLength()
    {
        Assert.Single(Validate(new GenreWriteRequest { Name = "" }));
        Assert.Single(Validate(new GenreWriteRequest { Name = new string('a', 101) }));
    }

    [Fact]
    public void ChangePasswordRequest_RequiresBothPasswordsAndMinimumNewPasswordLength()
    {
        Assert.Equal(2, Validate(new ChangePasswordRequest { CurrentPassword = "", NewPassword = "" }).Count);
        Assert.Single(Validate(new ChangePasswordRequest { CurrentPassword = "old", NewPassword = "1234567" }));
        Assert.Empty(Validate(new ChangePasswordRequest { CurrentPassword = "old", NewPassword = "12345678" }));
    }

    [Fact]
    public void UpdateProfileRequest_RequiresNameAndLimitsLength()
    {
        Assert.Single(Validate(new UpdateProfileRequest { DisplayName = "" }));
        Assert.Single(Validate(new UpdateProfileRequest { DisplayName = new string('a', 129) }));
        Assert.Empty(Validate(new UpdateProfileRequest { DisplayName = new string('a', 128) }));
    }

    [Fact]
    public void BanUserRequest_RequiresReasonAndLimitsLength()
    {
        Assert.Single(Validate(new BanUserRequest { Reason = "" }));
        Assert.Single(Validate(new BanUserRequest { Reason = new string('a', 1001) }));
    }

    [Fact]
    public void ChangeUserRoleRequest_RequiresRole()
    {
        Assert.Single(Validate(new ChangeUserRoleRequest { Role = "" }));
    }

    [Fact]
    public void TextRequestsRejectNullBytesAndUnpairedSurrogates()
    {
        Assert.Single(Validate(new GenreWriteRequest { Name = "Fantasy\0" }));
        Assert.Single(Validate(new BookWriteRequest
        {
            Title = "Book",
            Description = "text\ud800",
            PublishYear = 2024
        }));
        Assert.Single(Validate(new CreateCommentRequest { Text = "review\0" }));
        Assert.Single(Validate(new UpdateProfileRequest { DisplayName = "Reader\0" }));
    }

    [Fact]
    public void ValidRequestsHaveNoValidationErrors()
    {
        Assert.Empty(Validate(new RegisterRequest { Email = "reader@example.com", Password = "password123", DisplayName = "Reader" }));
        Assert.Empty(Validate(new LoginRequest { Email = "reader@example.com", Password = "password123" }));
        Assert.Empty(Validate(new BookWriteRequest { Title = "Book", Description = "Description", PublishYear = 2024 }));
        Assert.Empty(Validate(new GenreWriteRequest { Name = "Fantasy" }));
        Assert.Empty(Validate(new CreateCommentRequest { Text = "Review" }));
        Assert.Empty(Validate(new ChangePasswordRequest { CurrentPassword = "old", NewPassword = "new-password" }));
    }

    private static List<ValidationResult> Validate(object request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
        return results;
    }
}
