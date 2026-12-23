namespace Dukkan.Services.Models
{
    /// <summary>One choice of a dropdown list.</summary>
    public class Option
    {
        public string Value { get; set; }
        public string Text { get; set; }
        public bool Selected { get; set; }
    }
}
