namespace WebApi.Domain.Model;

internal static class Cpf
{
    public static bool IsValid(string? value)
    {
        if (value is null)
            return false;

        value = value.Trim();
        if (value.Length == 14 && value[3] == '.' && value[7] == '.' && value[11] == '-')
            value = value.Remove(11, 1).Remove(7, 1).Remove(3, 1);

        if (value.Length != 11 || value.Any(c => c < '0' || c > '9') ||
            value.All(c => c == value[0]))
            return false;

        for (var digit = 9; digit <= 10; digit++)
        {
            var sum = 0;
            for (var i = 0; i < digit; i++)
                sum += (value[i] - '0') * (digit + 1 - i);

            var remainder = sum % 11;
            var expected = remainder < 2 ? 0 : 11 - remainder;
            if (value[digit] - '0' != expected)
                return false;
        }

        return true;
    }
}
