#!/usr/bin/env python
# -*- coding: utf-8 -*-
import pyodbc
import sys
import io
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8', errors='replace')

CONN_STR = (
    "Driver={ODBC Driver 17 for SQL Server};"
    "Server=.;"
    "Database=DynamicDocumentsAssistant10;"
    "Trusted_Connection=yes;"
    "TrustServerCertificate=yes;"
)

conn = pyodbc.connect(CONN_STR, timeout=10)
cursor = conn.cursor()

# 1. Sessions table schema
print("=== Sessions Table Columns ===")
cursor.execute("""
    SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE, CHARACTER_MAXIMUM_LENGTH
    FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'Sessions'
    ORDER BY ORDINAL_POSITION
""")
for r in cursor.fetchall():
    print(f"  {r[0]:30s} {r[1]:15s} {r[2]:5s} {str(r[3]):>10s}")

# 2. GeneratedSections table schema
print("\n=== GeneratedSections Table Columns ===")
cursor.execute("""
    SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE, CHARACTER_MAXIMUM_LENGTH
    FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'GeneratedSections'
    ORDER BY ORDINAL_POSITION
""")
for r in cursor.fetchall():
    print(f"  {r[0]:30s} {r[1]:15s} {r[2]:5s} {str(r[3]):>10s}")

# 3. GeneratedDocuments table schema
print("\n=== GeneratedDocuments Table Columns ===")
cursor.execute("""
    SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE, CHARACTER_MAXIMUM_LENGTH
    FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'GeneratedDocuments'
    ORDER BY ORDINAL_POSITION
""")
for r in cursor.fetchall():
    print(f"  {r[0]:30s} {r[1]:15s} {r[2]:5s} {str(r[3]):>10s}")

# 4. GeneratedFields table schema
print("\n=== GeneratedFields Table Columns ===")
cursor.execute("""
    SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE, CHARACTER_MAXIMUM_LENGTH
    FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'GeneratedFields'
    ORDER BY ORDINAL_POSITION
""")
for r in cursor.fetchall():
    print(f"  {r[0]:30s} {r[1]:15s} {r[2]:5s} {str(r[3]):>10s}")

# 5. Sections for template 9
print("\n=== Sections for TemplateId=9 ===")
cursor.execute("""
    SELECT s.Id, s.SortOrder, s.Code, s.DisplayName
    FROM Sections s WHERE s.TemplateId = 9 ORDER BY s.SortOrder
""")
for r in cursor.fetchall():
    print(f"  Id={r[0]} Sort={r[1]} Code={r[2]} Display={r[3]}")

# 6. Fields for template 9 with actual codes/types
print("\n=== Fields for TemplateId=9 ===")
cursor.execute("""
    SELECT s.Code as SecCode, f.Id, f.FieldCode, f.DisplayName, f.FieldType,
           f.IsRequired, f.IncludeDynamicFields, f.SortOrder
    FROM Sections s
    INNER JOIN Fields f ON f.SectionId = s.Id
    WHERE s.TemplateId = 9
    ORDER BY s.SortOrder, f.SortOrder
""")
for r in cursor.fetchall():
    print(f"  [{r[0]}] Id={r[1]} Code={r[2]} Display={r[3]} Type={r[4]} Req={r[5]} DynF={r[6]} Sort={r[7]}")

# 7. Check FieldType values - are they int or string?
print("\n=== FieldType Column Type ===")
cursor.execute("""
    SELECT COLUMN_NAME, DATA_TYPE
    FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'Fields' AND COLUMN_NAME = 'FieldType'
""")
for r in cursor.fetchall():
    print(f"  {r[0]}: {r[1]}")

# 8. Check if there's a FieldTypes lookup table
print("\n=== FieldType Enum Mapping ===")
try:
    cursor.execute("SELECT * FROM FieldTypes ORDER BY Id")
    for r in cursor.fetchall():
        print(f"  {r}")
except:
    print("  No FieldTypes table found. Checking enum from code...")

# 9. DynamicFields for ParentFieldId=33
print("\n=== DynamicFields for ParentFieldId=33 ===")
cursor.execute("""
    SELECT df.Id, df.FieldCode, df.DisplayName, df.FieldType, df.SortOrder,
           df.IsRequired, df.DataProcessingTypeId
    FROM DynamicFields df
    WHERE df.ParentFieldId = 33
    ORDER BY df.SortOrder
""")
for r in cursor.fetchall():
    print(f"  Id={r[0]} Code={r[1]} Display={r[2]} Type={r[3]} Sort={r[4]} Req={r[5]} DPType={r[6]}")

conn.close()
