#!/bin/bash

# Скрипт для очистки базы данных (удаляет все кроме водителей и операторов)
# Использование: ./cleanup-db.sh

echo "🧹 Очистка базы данных..."
echo ""

# Выполняем SQL скрипт очистки
docker exec -i taxi-postgres psql -U taxi_operator -d taxi_service < infrastructure/postgres/cleanup_all_except_drivers_operators.sql

echo ""
echo "✅ База данных очищена!"
echo ""
echo "📊 Статистика:"
docker exec -i taxi-postgres psql -U taxi_operator -d taxi_service -c "SELECT 'Заказы' as таблица, COUNT(*) as количество FROM taxi_service.ride_requests UNION ALL SELECT 'Клиенты', COUNT(*) FROM taxi_service.clients UNION ALL SELECT 'Водители', COUNT(*) FROM taxi_service.drivers UNION ALL SELECT 'Операторы', COUNT(*) FROM taxi_service.operators UNION ALL SELECT 'Сообщения', COUNT(*) FROM taxi_service.chat_messages UNION ALL SELECT 'Назначения', COUNT(*) FROM taxi_service.driver_assignments;"
