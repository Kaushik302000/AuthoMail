using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace AM.Lib.Utilities
{
    public class ExcelHelper
    {

        public static DataTable ToDataTable<T>(List<T> items)
        {
            DataTable dataTable = new DataTable(typeof(T).Name);

            //Get all the properties
            PropertyInfo[] Props = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance);

            //Keep the PropertyInfo for each included column so values can be read directly,
            //instead of resolving the property by name again for every cell.
            List<PropertyInfo> columnProps = new List<PropertyInfo>(Props.Length);
            foreach (PropertyInfo prop in Props)
            {
                //Defining type of data column gives proper data table
                var type = (prop.PropertyType.IsGenericType && prop.PropertyType.GetGenericTypeDefinition() == typeof(Nullable<>) ? Nullable.GetUnderlyingType(prop.PropertyType) : prop.PropertyType);
                //Setting column names as Property names
                if (!prop.CustomAttributes.Any(c => c.AttributeType.Name == "ExcludeInExcel"))
                {
                    dataTable.Columns.Add(prop.Name, type);
                    columnProps.Add(prop);
                }
            }

            dataTable.BeginLoadData();
            foreach (T item in items)
            {
                var values = new object[columnProps.Count];
                for (int i = 0; i < columnProps.Count; i++)
                {
                    //inserting property values to datatable rows
                    values[i] = columnProps[i].GetValue(item, null);
                }
                dataTable.Rows.Add(values);
            }
            dataTable.EndLoadData();

            return dataTable;
        }
        public static MemoryStream ExportDataSet(DataTable table)
        {
            MemoryStream memoryStream = new MemoryStream();
            using (var workbook = SpreadsheetDocument.Create(memoryStream, DocumentFormat.OpenXml.SpreadsheetDocumentType.Workbook))
            {
                var workbookPart = workbook.AddWorkbookPart();
                var sheetPart = workbookPart.AddNewPart<WorksheetPart>();

                int columnCount = table.Columns.Count;

                //Stream the rows straight into the worksheet part rather than building the whole
                //sheet as an in-memory element tree, which does not scale for large reports.
                using (OpenXmlWriter writer = OpenXmlWriter.Create(sheetPart))
                {
                    writer.WriteStartElement(new DocumentFormat.OpenXml.Spreadsheet.Worksheet());
                    writer.WriteStartElement(new DocumentFormat.OpenXml.Spreadsheet.SheetData());

                    var cell = new DocumentFormat.OpenXml.Spreadsheet.Cell
                    {
                        DataType = DocumentFormat.OpenXml.Spreadsheet.CellValues.String
                    };

                    writer.WriteStartElement(new DocumentFormat.OpenXml.Spreadsheet.Row());
                    foreach (System.Data.DataColumn column in table.Columns)
                    {
                        cell.CellValue = new DocumentFormat.OpenXml.Spreadsheet.CellValue(column.ColumnName);
                        writer.WriteElement(cell);
                    }
                    writer.WriteEndElement();

                    foreach (System.Data.DataRow dsrow in table.Rows)
                    {
                        writer.WriteStartElement(new DocumentFormat.OpenXml.Spreadsheet.Row());
                        for (int i = 0; i < columnCount; i++)
                        {
                            cell.CellValue = new DocumentFormat.OpenXml.Spreadsheet.CellValue(dsrow[i].ToString());
                            writer.WriteElement(cell);
                        }
                        writer.WriteEndElement();
                    }

                    writer.WriteEndElement(); //SheetData
                    writer.WriteEndElement(); //Worksheet
                }

                workbookPart.Workbook = new DocumentFormat.OpenXml.Spreadsheet.Workbook();
                var sheets = workbookPart.Workbook.AppendChild(new DocumentFormat.OpenXml.Spreadsheet.Sheets());
                sheets.Append(new DocumentFormat.OpenXml.Spreadsheet.Sheet
                {
                    Id = workbookPart.GetIdOfPart(sheetPart),
                    SheetId = 1,
                    Name = "Sheet1"
                });
                workbookPart.Workbook.Save();

                return memoryStream;
            }
        }

    }
}
