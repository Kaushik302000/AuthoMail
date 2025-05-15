CREATE TABLE [Common].[ClientWhiteListIPs]
(	
    [ClientId] INT NOT NULL, 
    [IPs] NVARCHAR(MAX) NOT NULL
)
--FK with Common.Clients
--Unique Index on ClientId and IPs