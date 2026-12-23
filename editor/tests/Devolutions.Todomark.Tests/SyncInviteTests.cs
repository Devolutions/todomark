namespace Devolutions.Todomark.Tests;

using System.Text;
using Devolutions.Todomark.Sync;
using Xunit;

public class SyncInviteTests
{
    [Fact]
    public void A_link_round_trips_with_every_character()
    {
        SyncInvite invite = new("ana-b", "todomark.library", "correct horse & battery=staple/é", "github_pat_11ABC_def");
        string link = invite.ToLink();
        Assert.StartsWith("todomark://sync?repo=ana-b%2Ftodomark.library&pass=", link);
        Assert.Equal(invite, SyncInvite.Parse(link));
        Assert.Equal(invite, SyncInvite.Parse("  " + link + "\n"));
    }

    [Fact]
    public void A_link_without_secrets_carries_only_the_repository()
    {
        Assert.Equal("todomark://sync?repo=ana%2Flib", new SyncInvite("ana", "lib").ToLink());
        Assert.Equal(new SyncInvite("ana", "lib"), SyncInvite.Parse("todomark://sync?repo=ana/lib"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://github.com/ana/lib")]
    [InlineData("todomark://sync?pass=x")]
    [InlineData("todomark://sync?repo=ana")]
    [InlineData("todomark://sync?repo=ana/lib/more")]
    [InlineData("todomark://sync?repo=ana/li b")]
    [InlineData("todomark://sync?repo=../lib%2F")]
    [InlineData("todomark://sync?repo")]
    public void Anything_else_is_not_an_invite(string? text) => Assert.Null(SyncInvite.Parse(text));

    [Fact]
    public void The_code_grows_with_the_text_and_keeps_its_fixed_patterns()
    {
        Assert.Equal(21, QrCode.Encode("todomark").Size);
        QrCode code = QrCode.Encode(new SyncInvite("ana", "todomark-library", "a passphrase of some length", "github_pat_" + new string('A', 82)).ToLink());
        Assert.True(code.Size > 21);
        Assert.Equal(0, (code.Size - 17) % 4);

        // A finder in three corners: dark centre, light ring, dark border; and the timing line between them.
        foreach ((int x, int y) in new[] { (0, 0), (code.Size - 7, 0), (0, code.Size - 7) })
        {
            Assert.True(code[x, y] && code[x + 6, y + 6] && code[x + 3, y + 3]);
            Assert.False(code[x + 1, y + 1] || code[x + 5, y + 5]);
        }

        Assert.True(code[8, 6] && !code[9, 6] && code[10, 6]);
    }

    private static string Picture(QrCode code)
    {
        StringBuilder text = new();
        for (int y = 0; y < code.Size; y++)
        {
            for (int x = 0; x < code.Size; x++)
            {
                text.Append(code[x, y] ? '#' : '.');
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    // This picture was read back by another program (OpenCV's QR reader), as were a 57 and a 113 module one: a change to
    // the encoder that alters it has to be read back again before this value is replaced.
    [Fact]
    public void The_code_is_the_one_a_reader_understood()
    {
        string picture = Picture(QrCode.Encode("todomark://sync?repo=ana%2Flib"));
        Assert.Equal(29, picture.IndexOf('\n'));
        Assert.Equal("D02397ECB6D919EC310F93CB94B21941A8F8029B967435D3B05F9ED5CCE27344", System.Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(picture))));
    }
}
