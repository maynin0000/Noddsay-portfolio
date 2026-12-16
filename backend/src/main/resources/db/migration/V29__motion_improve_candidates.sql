-- V28 is reserved by S15P31A206-287. Deploy that migration before V29.
CREATE TABLE noddsay.motion_improve_candidates (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    candidate_key text NOT NULL UNIQUE,
    payload jsonb NOT NULL,
    payload_hash text NOT NULL,
    revision bigint NOT NULL DEFAULT 1 CHECK (revision > 0),
    status text NOT NULL CHECK (status IN ('pending','approved','rejected','mr_pending','mr_created')),
    reason text NOT NULL DEFAULT '',
    proposed_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    decided_at timestamptz,
    decided_by uuid REFERENCES noddsay.accounts(user_id) ON DELETE SET NULL,
    claim_id uuid UNIQUE,
    claimed_at timestamptz,
    mr_url text,
    mr_iid integer,
    mr_branch text,
    mr_created_at timestamptz,
    CHECK (status <> 'rejected' OR length(btrim(reason)) > 0),
    CHECK ((status IN ('mr_pending','mr_created')) = (claim_id IS NOT NULL)),
    CHECK ((status = 'mr_created') = (mr_url IS NOT NULL AND mr_iid IS NOT NULL AND mr_branch IS NOT NULL))
);
CREATE INDEX motion_improve_candidates_status_updated_idx
    ON noddsay.motion_improve_candidates(status, updated_at DESC, id);
