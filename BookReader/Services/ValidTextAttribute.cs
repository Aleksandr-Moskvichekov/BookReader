using System.ComponentModel.DataAnnotations;

namespace BookReader.Services;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class ValidTextAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is not string text)
            return ValidationResult.Success;

        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character == '\0')
                return new ValidationResult("Текст содержит недопустимые символы.");

            if (char.IsHighSurrogate(character))
            {
                if (index + 1 >= text.Length || !char.IsLowSurrogate(text[index + 1]))
                    return new ValidationResult("Текст содержит недопустимые символы.");
                index++;
            }
            else if (char.IsLowSurrogate(character))
            {
                return new ValidationResult("Текст содержит недопустимые символы.");
            }
        }

        return ValidationResult.Success;
    }
}
