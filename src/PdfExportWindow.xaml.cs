using System.Windows;
using WomMail.Models;
using WomMail.UI;

namespace WomMail;

/// <summary>Fragt vor dem PDF-Export, was mit den Anhängen passieren soll.</summary>
public partial class PdfExportWindow : Window
{
    public PdfAttachmentMode Mode { get; private set; }
    public bool OpenAfterSave { get; private set; }

    public PdfExportWindow(string? subject, IReadOnlyList<AttachmentEntry> attachments, PdfAttachmentMode lastMode, bool openAfter)
    {
        InitializeComponent();
        SubjectText.Text = string.IsNullOrWhiteSpace(subject) ? "(kein Betreff)" : subject;
        AttachInfo.Text = attachments.Count == 1 ? "Diese E-Mail hat 1 Anhang" : $"Diese E-Mail hat {attachments.Count} Anhänge";
        AttachNames.ItemsSource = attachments;
        OpenBox.IsChecked = openAfter;

        (lastMode switch
        {
            PdfAttachmentMode.Separate => OptSeparate,
            PdfAttachmentMode.None => OptNone,
            _ => OptEmbed
        }).IsChecked = true;
    }

    void Ok_Click(object sender, RoutedEventArgs e)
    {
        Mode = OptSeparate.IsChecked == true ? PdfAttachmentMode.Separate
             : OptNone.IsChecked == true ? PdfAttachmentMode.None
             : PdfAttachmentMode.Embed;
        OpenAfterSave = OpenBox.IsChecked == true;
        DialogResult = true;
    }
}
