using System;
using System.Globalization;
using System.Net.Mail;
using System.Text;

namespace Noddsay.Networking
{
    // Client hints follow the server contract; the server remains authoritative.
    public static class AccountInput
    {
        public static int CodePoints(string value)
        {
            if (value == null) return -1;
            int count = 0;
            for (int i = 0; i < value.Length; i++, count++)
            {
                if (char.IsHighSurrogate(value[i]))
                { if (++i >= value.Length || !char.IsLowSurrogate(value[i])) return -1; }
                else if (char.IsLowSurrogate(value[i])) return -1;
            }
            return count;
        }
        public static bool Password(string value) => CodePoints(value) >= 12 && CodePoints(value) <= 128;
        public static bool DisplayName(string value)
        {
            if (CodePoints(value) < 0) return false;
            value = value.Trim().Normalize(NormalizationForm.FormC);
            if (CodePoints(value) < 2 || CodePoints(value) > 40) return false;
            for (int i = 0; i < value.Length; i++)
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(value, i);
                if (category == UnicodeCategory.Control || category == UnicodeCategory.Format) return false;
                if (char.IsHighSurrogate(value[i])) i++;
            }
            return true;
        }
        public static bool Email(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 254) return false;
            try { value = value.Trim(); return new MailAddress(value).Address == value && value.Contains("@"); }
            catch (FormatException) { return false; }
        }
    }
}
