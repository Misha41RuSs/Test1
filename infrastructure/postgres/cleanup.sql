-- Скрипт для очистки данных из базы данных
-- ВНИМАНИЕ: Этот скрипт удаляет все данные, кроме операторов!

SET search_path TO taxi_service, public;

-- Отключаем проверку внешних ключей временно для быстрой очистки
SET session_replication_role = 'replica';

-- Удаляем данные в правильном порядке (с учетом внешних ключей)
TRUNCATE TABLE chat_messages CASCADE;
TRUNCATE TABLE driver_assignments CASCADE;
TRUNCATE TABLE ride_requests CASCADE;
TRUNCATE TABLE clients CASCADE;
TRUNCATE TABLE drivers CASCADE;
TRUNCATE TABLE operator_audit_log CASCADE;

-- Включаем обратно проверку внешних ключей
SET session_replication_role = 'origin';

-- Проверяем, что данные удалены
SELECT 
    (SELECT COUNT(*) FROM ride_requests) as ride_requests_count,
    (SELECT COUNT(*) FROM clients) as clients_count,
    (SELECT COUNT(*) FROM drivers) as drivers_count,
    (SELECT COUNT(*) FROM chat_messages) as chat_messages_count,
    (SELECT COUNT(*) FROM driver_assignments) as driver_assignments_count,
    (SELECT COUNT(*) FROM operators) as operators_count;


