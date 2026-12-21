DO $$
BEGIN
    IF EXISTS (
        SELECT 1
        FROM information_schema.columns
        WHERE table_schema = 'public'
          AND table_name = 'jm_jobs'
          AND column_name = 'nextexecutetime'
          AND data_type = 'timestamp without time zone'
    ) THEN
        ALTER TABLE public.jm_jobs ALTER COLUMN lastexecutetime TYPE timestamptz USING lastexecutetime AT TIME ZONE 'UTC';
        ALTER TABLE public.jm_jobs ALTER COLUMN nextexecutetime TYPE timestamptz USING nextexecutetime AT TIME ZONE 'UTC';
    END IF;
END $$;
