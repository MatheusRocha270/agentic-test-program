-- Controlli di integrità eseguiti dopo ogni sessione dell'agente.
-- L'output finisce in integrita-db.txt nella cartella del report.
SET NOCOUNT ON;

PRINT '=== Righe che violano vincoli FOREIGN KEY o CHECK (anche disabilitati) ===';
DBCC CHECKCONSTRAINTS WITH ALL_CONSTRAINTS, NO_INFOMSGS;

PRINT '';
PRINT '=== Vincoli disabilitati o non attendibili ===';
SELECT OBJECT_NAME(parent_object_id) AS tabella, name AS vincolo, is_disabled, is_not_trusted
FROM sys.foreign_keys
WHERE is_disabled = 1 OR is_not_trusted = 1;

PRINT '';
PRINT '=== Righe per tabella ===';
SELECT s.name + '.' + t.name AS tabella, SUM(p.rows) AS righe
FROM sys.tables t
JOIN sys.schemas s ON s.schema_id = t.schema_id
JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
GROUP BY s.name, t.name
ORDER BY s.name, t.name;

PRINT '';
PRINT '=== Controlli specifici dell''app (DA ADATTARE ai nomi delle tue tabelle) ===';

-- Relazioni senza FK: elementi che puntano a un tipo inesistente
-- SELECT e.Id, e.Nome, e.TipoId
-- FROM dbo.Elementi e
-- LEFT JOIN dbo.Tipi t ON t.Id = e.TipoId
-- WHERE t.Id IS NULL;

-- Relazioni duplicate (nei due versi)
-- SELECT CASE WHEN ElementoA < ElementoB THEN ElementoA ELSE ElementoB END AS A,
--        CASE WHEN ElementoA < ElementoB THEN ElementoB ELSE ElementoA END AS B,
--        COUNT(*) AS volte
-- FROM dbo.Relazioni
-- GROUP BY CASE WHEN ElementoA < ElementoB THEN ElementoA ELSE ElementoB END,
--          CASE WHEN ElementoA < ElementoB THEN ElementoB ELSE ElementoA END
-- HAVING COUNT(*) > 1;

-- Relazioni di un elemento con se stesso
-- SELECT * FROM dbo.Relazioni WHERE ElementoA = ElementoB;

-- Testi salvati con spazi iniziali/finali o vuoti
-- SELECT Id, Nome FROM dbo.Elementi WHERE Nome <> LTRIM(RTRIM(Nome)) OR LTRIM(RTRIM(Nome)) = '';
