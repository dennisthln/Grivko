INSERT INTO documents ("Id", "TenantId", "FileName", "Title", "Category", "ContentType", "SizeBytes", "UploadedByUserId", "LetterId", "CreatedAt", "UpdatedAt")
SELECT gen_random_uuid(), l."TenantId", left(l."Title" || '.pdf', 255), l."Title", 'Brief', 'application/pdf', 0, l."CreatedByUserId", l."Id", l."CreatedAt", l."UpdatedAt"
FROM letters l
WHERE NOT EXISTS (SELECT 1 FROM documents d WHERE d."TenantId" = l."TenantId" AND d."LetterId" = l."Id");
