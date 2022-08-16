CREATE PROCEDURE [dbo].[usp_UpdateNordisResponseData]
@PrintBatchId INT,
@MailPieceId INT,
@ShippingStatus VARCHAR(128),
@ShippingCost DECIMAL(7,4) = NULL,
@WeightMeasured DECIMAL(7,4) = NULL,
@ProcessedOn DATETIME = NULL,
@PrintVendorCode VARCHAR(128)
AS
BEGIN
	-- SET NOCOUNT ON added to prevent extra result sets from
	-- interfering with SELECT statements.
	SET NOCOUNT ON;

	IF(@ShippingStatus='PulledBack')
	BEGIN
		UPDATE AM.MailPieces
		SET
		ShippingStatus=@ShippingStatus,
		PulledBackOn = @ProcessedOn,
		MissedSLAReason='NA'
		WHERE PrintBatchId=@PrintBatchId AND Id=@MailPieceId
	END
	ELSE
	BEGIN
		DECLARE @MissedSLAReason VARCHAR(50),@DueDate DATETIME,@MaxSubmissionTime DATETIME,@BatchSubmittedOn DATETIME,@BufferTime INT,@MailBatchId INT

		SET @BufferTime = (SELECT CAST([Value] AS INT) FROM Common.SystemSettings WHERE Id='Common_ProcessingBufferTime')

		SELECT @DueDate=DueDate,@MaxSubmissionTime=MaxSubmissionTime,@MailBatchId=MailBatchId FROM AM.MailPieces WHERE Id=@MailPieceId
		
		SELECT @BatchSubmittedOn= SubmittedToShippingOn FROM AM.MailBatches WHERE Id = @MailBatchId

		IF(@ProcessedOn<=@DueDate)
		BEGIN
			SET @MissedSLAReason='NA'
		END
		ELSE IF(DATEDIFF(MIN,@BatchSubmittedOn,@MaxSubmissionTime)>@BufferTime)
		BEGIN
			SET @MissedSLAReason='AM'
		END
		ELSE IF(@PrintVendorCode='CL_DALLAS')
		BEGIN
			SET @MissedSLAReason='DALLAS_CL'
		END
		ELSE
		BEGIN
			SET @MissedSLAReason='NORDIS'
		END

		
		UPDATE AM.MailPieces
		SET
		ShippingStatus=@ShippingStatus,
		ShippingCost=@ShippingCost,
		[Weight] = @WeightMeasured,
		ShippedOn = @ProcessedOn,
		PrintedOn = @ProcessedOn,
		MissedSLAReason=@MissedSLAReason
		WHERE PrintBatchId=@PrintBatchId AND Id=@MailPieceId
	END	
END



























