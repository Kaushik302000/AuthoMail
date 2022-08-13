CREATE  PROCEDURE [dbo].[usp_GetMailPieceDataByPrintTrailId] 
@printTrailId INT
AS
BEGIN
	-- SET NOCOUNT ON added to prevent extra result sets FROM
	-- interfering with SELECT statements.
	SET NOCOUNT ON;

	SELECT MP.Id AS MailPieceId,MP.EffectiveReceivedOnEst, MP.ClientId,MP.DocTypeId,PCD.ShippingCarrier,
	PCD.ShippingServiceType,C.AppCode,CASE WHEN C.Alias IS NULL OR C.Alias='' THEN C.AppCode ELSE C.Alias END AS Alias,MP.DueDate AS MailPieceDueDate,PCD.EnvelopeId
	,D.BREEnvelopeId,E.EnvelopeName,E.PartNumber AS EnvelopePartNo,E.EnvelopeName AS EnvelopeDesc
	,(SELECT [Value] FROM AM.MailPieceCustomInfo MPC WHERE MPC.[Key]='CustomerId' AND MPC.MailPieceId=MP.Id) AS CustomerId
	,ISNULL((SELECT [Value] FROM AM.MailPieceCustomInfo MPC WHERE MPC.[Key]='CheckPageNumbers' AND MPC.MailPieceId=MP.Id),'') AS ChecksPageNumbers
	,CAST((CASE WHEN LEN(LTRIM(RTRIM(MP.RcptAddressCountry))) >0 THEN 1 ELSE 0 END )AS BIT) AS IsForeignAddress,MP.ShipperId, MP.Inserts
	,CAST(CASE WHEN d.IsChecks IS NULL THEN 0 ELSE d.IsChecks END AS BIT) IsChecks,PC.DocumentCode,MP.TotalPages,MP.ShippingStatus
	,CAST(MP.Id AS VARCHAR(128))+'_'+MP.FileName AS [PdfFileName],MP.IsQCRequested
	,InsertsPartNos=STUFF
	(  
		(  
		SELECT DISTINCT '|'+ CAST([PartNumber] AS VARCHAR(MAX))  
		FROM Common.Envelopes   
		WHERE UPPER(EnvelopeName) IN (SELECT UPPER(RTRIM(LTRIM(value))) FROM string_split((MP.Inserts),',') WHERE RTRIM(LTRIM(value)) <>'')   
		FOR XMl PATH('')  
	),1,1,'')
	FROM AM.MailPieces MP
	INNER JOIN AM.MailBatches MB ON MP.MailBatchId=MB.Id
	INNER JOIN [AM].[DocTypes] d ON mp.DocTypeId=d.Id
	INNER JOIN Common.PnSConfigDetail PCD ON MP.PnSConfigDetailId = pcd.Id
	INNER JOIN Common.PnSConfig PC ON PCD.PnSConfigId=PC.Id
	INNER JOIN Common.Clients C ON C.Id=BS.ClientId
	LEFT OUTER JOIN Common.Envelopes E ON PCD.EnvelopeId=E.Id
	WHERE MB.PipelineStatus='Prepped' AND  MB.IsPrepped = 1 AND MB.IsSubmittedToShipping = 0 AND MP.PrintBatchId IS NULL AND MP.PrintTrailId=@printTrailId
	
END
