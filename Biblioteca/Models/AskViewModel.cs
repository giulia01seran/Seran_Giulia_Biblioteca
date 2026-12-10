using System.ComponentModel.DataAnnotations;

public class AskViewModel
{
    [Display(Name = "Întrebarea"), Required, StringLength(1000)]
    public string Question { get; set; } = "";
    public string? Answer { get; set; }
    public List<DocumentHit> Sources { get; set; } = [];
    public long Milliseconds { get; set; }
}
