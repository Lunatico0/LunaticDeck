using MacroDeckHost.Application.Actions;
using MacroDeckHost.Application.Ui.Transport.Messages.Actions;

namespace MacroDeckHost.Tests.UnitTests.Ui.Transport;

[TestFixture]
public class ActionExecutionDtoMapperTests
{
	private static FlowExecutionResult PausedResult()
	{
		return new FlowExecutionResult { ExecutionId = Guid.NewGuid(), Status = FlowExecutionStatus.Paused };
	}

	[Test]
	public void A_paused_run_reaches_the_wire_as_paused_without_an_error()
	{
		var dto = ActionExecutionDtoMapper.ToDto(PausedResult());
		var evt = ActionExecutionDtoMapper.ToStatusEvent(PausedResult(), "widget-1", "press");

		Assert.Multiple(() =>
		{
			Assert.That(dto.Status, Is.EqualTo(ActionExecutionStatus.Paused));
			Assert.That(dto.Error, Is.Null);
			Assert.That(evt.Status, Is.EqualTo(ActionExecutionStatus.Paused));
			Assert.That(evt.Error, Is.Null);
		});
	}

	[Test]
	public void A_paused_run_is_neither_a_success_nor_a_failure()
	{
		Assert.Multiple(() =>
		{
			Assert.That(ActionExecutionDtoMapper.IsSuccess(ActionExecutionStatus.Paused), Is.False);
			Assert.That(ActionExecutionDtoMapper.IsFailure(ActionExecutionStatus.Paused), Is.False);
			Assert.That(ActionExecutionDtoMapper.IsFailure(ActionExecutionStatus.Failed), Is.True);
			Assert.That(ActionExecutionDtoMapper.IsFailure(ActionExecutionStatus.PartiallyFailed), Is.True);
			Assert.That(ActionExecutionDtoMapper.IsFailure(ActionExecutionStatus.Cancelled), Is.True);
			Assert.That(ActionExecutionDtoMapper.IsFailure(ActionExecutionStatus.Succeeded), Is.False);
			Assert.That(ActionExecutionDtoMapper.IsFailure(ActionExecutionStatus.Accepted), Is.False);
		});
	}
}
