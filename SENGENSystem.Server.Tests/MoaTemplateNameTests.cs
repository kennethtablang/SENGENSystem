using SENGENSystem.Server.Features.Ojt;

namespace SENGENSystem.Server.Tests
{
    public class MoaTemplateNameTests
    {
        [Theory]
        [InlineData("Guided by {Coordinator}.")]
        [InlineData("Guided by {Supervisor}.")] // wording saved before the field was renamed
        public void The_coordinator_is_filled_in_under_the_new_and_the_old_field_name(string text)
        {
            Assert.Null(MoaTemplate.Validate(text));
            var line = Assert.Single(MoaTemplate.Fill(text, MoaTemplate.SampleValues()));
            Assert.Equal("Guided by Ana Lopez.", string.Concat(line.Spans.Select(s => s.Text)));
        }
    }
}
