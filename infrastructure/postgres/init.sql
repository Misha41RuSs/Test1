-- Initializes the Postgres schema for the taxi dispatcher project.
-- This script is mounted into /docker-entrypoint-initdb.d via docker-compose.

CREATE SCHEMA IF NOT EXISTS taxi_service;

-- Create pgcrypto extension in public schema (it will be accessible via search_path)
CREATE EXTENSION IF NOT EXISTS "pgcrypto" SCHEMA public;

SET search_path TO taxi_service, public;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_type WHERE typname = 'driver_status') THEN
        EXECUTE 'CREATE TYPE taxi_service.driver_status AS ENUM (
            ''offline'',
            ''available'',
            ''on_ride'',
            ''inactive''
        )';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_type WHERE typname = 'ride_status') THEN
        EXECUTE 'CREATE TYPE taxi_service.ride_status AS ENUM (
            ''pending'',
            ''searching_driver'',
            ''assigned'',
            ''driver_en_route'',
            ''client_on_board'',
            ''completed'',
            ''cancelled''
        )';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_type WHERE typname = 'assignment_status') THEN
        EXECUTE 'CREATE TYPE taxi_service.assignment_status AS ENUM (
            ''assigned'',
            ''accepted'',
            ''rejected'',
            ''timeout'',
            ''cancelled'',
            ''finished''
        )';
    END IF;
END $$;

CREATE TABLE IF NOT EXISTS operators
(
    operator_id      UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    full_name        TEXT                        NOT NULL,
    username         TEXT                        NOT NULL UNIQUE,
    password_hash    TEXT                        NOT NULL,
    password_salt    TEXT,
    role             TEXT                        NOT NULL DEFAULT 'dispatcher'
        CHECK (role IN ('dispatcher', 'supervisor', 'admin')),
    is_active        BOOLEAN                     NOT NULL DEFAULT TRUE,
    last_login_at    TIMESTAMPTZ,
    created_at       TIMESTAMPTZ                 NOT NULL DEFAULT now(),
    updated_at       TIMESTAMPTZ                 NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS drivers
(
    driver_id            UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    full_name            TEXT                        NOT NULL,
    phone                TEXT                        NOT NULL,
    license_number       TEXT                        NOT NULL UNIQUE,
    car_make             TEXT,
    car_model            TEXT,
    car_color            TEXT,
    plate_number         TEXT                        NOT NULL UNIQUE,
    status               driver_status               NOT NULL DEFAULT 'offline',
    current_rating       NUMERIC(3,2)                NOT NULL DEFAULT 5.00
        CHECK (current_rating BETWEEN 0 AND 5),
    completed_rides      INTEGER                     NOT NULL DEFAULT 0,
    last_known_latitude  NUMERIC(9,6),
    last_known_longitude NUMERIC(9,6),
    is_verified          BOOLEAN                     NOT NULL DEFAULT FALSE,
    created_at           TIMESTAMPTZ                 NOT NULL DEFAULT now(),
    updated_at           TIMESTAMPTZ                 NOT NULL DEFAULT now(),
    last_online_at       TIMESTAMPTZ
);

CREATE TABLE IF NOT EXISTS clients
(
    client_id        UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    telegram_user_id BIGINT                     NOT NULL UNIQUE,
    telegram_username TEXT,
    full_name        TEXT,
    phone            TEXT,
    language_code    TEXT,
    is_blocked       BOOLEAN                    NOT NULL DEFAULT FALSE,
    last_seen_at     TIMESTAMPTZ,
    created_at       TIMESTAMPTZ                NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS ride_requests
(
    ride_request_id   UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    client_id         UUID                  NOT NULL REFERENCES clients(client_id),
    pickup_address    TEXT                  NOT NULL,
    pickup_latitude   NUMERIC(9,6),
    pickup_longitude  NUMERIC(9,6),
    dropoff_address   TEXT,
    dropoff_latitude  NUMERIC(9,6),
    dropoff_longitude NUMERIC(9,6),
    additional_notes  TEXT,
    status            ride_status           NOT NULL DEFAULT 'pending',
    fare_estimate     NUMERIC(10,2),
    currency_code     CHAR(3)               NOT NULL DEFAULT 'RUB',
    requested_via     TEXT                  NOT NULL DEFAULT 'telegram',
    requested_at      TIMESTAMPTZ           NOT NULL DEFAULT now(),
    assigned_at       TIMESTAMPTZ,
    completed_at      TIMESTAMPTZ,
    cancelled_at      TIMESTAMPTZ,
    cancellation_reason TEXT,
    assigned_operator_id UUID REFERENCES operators(operator_id)
);

CREATE TABLE IF NOT EXISTS driver_assignments
(
    assignment_id   UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    ride_request_id UUID NOT NULL REFERENCES ride_requests(ride_request_id) ON DELETE CASCADE,
    driver_id       UUID NOT NULL REFERENCES drivers(driver_id),
    operator_id     UUID REFERENCES operators(operator_id),
    status          assignment_status NOT NULL DEFAULT 'assigned',
    assigned_at     TIMESTAMPTZ       NOT NULL DEFAULT now(),
    responded_at    TIMESTAMPTZ,
    started_at      TIMESTAMPTZ,
    finished_at     TIMESTAMPTZ,
    cancelled_at    TIMESTAMPTZ,
    cancellation_reason TEXT
);

CREATE TABLE IF NOT EXISTS chat_messages
(
    message_id      UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    ride_request_id UUID REFERENCES ride_requests(ride_request_id) ON DELETE CASCADE,
    client_id       UUID REFERENCES clients(client_id) ON DELETE SET NULL,
    driver_id       UUID REFERENCES drivers(driver_id) ON DELETE SET NULL,
    operator_id     UUID REFERENCES operators(operator_id) ON DELETE SET NULL,
    sender_role     TEXT NOT NULL CHECK (sender_role IN ('client','driver','operator','system')),
    message_body    TEXT NOT NULL,
    sent_at         TIMESTAMPTZ NOT NULL DEFAULT now(),
    is_read         BOOLEAN NOT NULL DEFAULT FALSE
);

CREATE TABLE IF NOT EXISTS operator_audit_log
(
    audit_id     UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    operator_id  UUID REFERENCES operators(operator_id),
    event_type   TEXT NOT NULL,
    payload      JSONB,
    created_at   TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE OR REPLACE FUNCTION set_updated_at()
RETURNS TRIGGER AS $$
BEGIN
    NEW.updated_at = now();
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.triggers
        WHERE trigger_name = 'set_operators_updated_at'
          AND event_object_table = 'operators'
    ) THEN
        CREATE TRIGGER set_operators_updated_at
            BEFORE UPDATE ON operators
            FOR EACH ROW
            EXECUTE FUNCTION set_updated_at();
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM information_schema.triggers
        WHERE trigger_name = 'set_drivers_updated_at'
          AND event_object_table = 'drivers'
    ) THEN
        CREATE TRIGGER set_drivers_updated_at
            BEFORE UPDATE ON drivers
            FOR EACH ROW
            EXECUTE FUNCTION set_updated_at();
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS idx_drivers_status ON drivers(status);
CREATE INDEX IF NOT EXISTS idx_clients_telegram_id ON clients(telegram_user_id);
CREATE INDEX IF NOT EXISTS idx_ride_requests_status ON ride_requests(status);
CREATE INDEX IF NOT EXISTS idx_driver_assignments_ride ON driver_assignments(ride_request_id);
CREATE INDEX IF NOT EXISTS idx_driver_assignments_driver ON driver_assignments(driver_id);

-- Seed an initial operator and sample drivers for local testing. Passwords are hashed with bcrypt.
-- Test operator: username=admin, password=admin123
INSERT INTO operators (operator_id, full_name, username, password_hash, role)
SELECT gen_random_uuid(), 'Главный оператор', 'admin', public.crypt('admin123', public.gen_salt('bf')), 'admin'
WHERE NOT EXISTS (SELECT 1 FROM operators WHERE username = 'admin');

-- Seed sample drivers
INSERT INTO drivers (driver_id, full_name, phone, license_number, car_make, car_model, car_color, plate_number, status, is_verified, current_rating)
SELECT gen_random_uuid(), 'Иван Петров', '+79991234567', 'LIC-001', 'Toyota', 'Camry', 'Синий', 'A123BC77', 'available', TRUE, 4.8
WHERE NOT EXISTS (SELECT 1 FROM drivers WHERE license_number = 'LIC-001');

INSERT INTO drivers (driver_id, full_name, phone, license_number, car_make, car_model, car_color, plate_number, status, is_verified, current_rating)
SELECT gen_random_uuid(), 'Сергей Иванов', '+79997654321', 'LIC-002', 'Hyundai', 'Solaris', 'Белый', 'B456DE77', 'available', TRUE, 4.9
WHERE NOT EXISTS (SELECT 1 FROM drivers WHERE license_number = 'LIC-002');

INSERT INTO drivers (driver_id, full_name, phone, license_number, car_make, car_model, car_color, plate_number, status, is_verified, current_rating)
SELECT gen_random_uuid(), 'Александр Козлов', '+79995551234', 'LIC-003', 'Kia', 'Rio', 'Серый', 'C789FG77', 'available', TRUE, 4.7
WHERE NOT EXISTS (SELECT 1 FROM drivers WHERE license_number = 'LIC-003');

INSERT INTO drivers (driver_id, full_name, phone, license_number, car_make, car_model, car_color, plate_number, status, is_verified, current_rating)
SELECT gen_random_uuid(), 'Дмитрий Смирнов', '+79993334455', 'LIC-004', 'Volkswagen', 'Polo', 'Чёрный', 'D012HI77', 'offline', TRUE, 4.6
WHERE NOT EXISTS (SELECT 1 FROM drivers WHERE license_number = 'LIC-004');

INSERT INTO drivers (driver_id, full_name, phone, license_number, car_make, car_model, car_color, plate_number, status, is_verified, current_rating)
SELECT gen_random_uuid(), 'Михаил Новиков', '+79996667788', 'LIC-005', 'Skoda', 'Rapid', 'Красный', 'E345JK77', 'available', TRUE, 4.5
WHERE NOT EXISTS (SELECT 1 FROM drivers WHERE license_number = 'LIC-005');

