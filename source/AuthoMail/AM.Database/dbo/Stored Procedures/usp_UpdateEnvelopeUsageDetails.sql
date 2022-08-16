CREATE PROCEDURE [dbo].[usp_UpdateEnvelopeUsageDetails] 
@PrintTrailBatchId INT,
@EnvelopeId INT,
@ShipperId INT,
@Quantity INT,
@CurrentTime DATETIME
AS
BEGIN
	-- SET NOCOUNT ON added to prevent extra result sets FROM
	-- interfering with SELECT statements.
	SET NOCOUNT ON;

	INSERT INTO [PnS].[EnvelopeUsage]([PrintTrailBatchId],[EnvelopeId],[Quantity],[InsertedOn])
	VALUES(@PrintTrailBatchId,@EnvelopeId,@Quantity,@CurrentTime)

	UPDATE Common.EnvelopeStock
	SET
	CurrentQuantity=CurrentQuantity-@Quantity
	WHERE EnvelopeId=@EnvelopeId AND ShipperId=@ShipperId
	
END
