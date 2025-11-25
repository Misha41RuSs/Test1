# Очистка базы данных

## Описание

Скрипт для очистки всех данных из базы данных, кроме водителей и операторов. Полезно при тестировании или когда нужно начать с чистого листа.

## Что удаляется

- ✅ Все заказы (ride_requests)
- ✅ Все клиенты (clients)
- ✅ Все сообщения (chat_messages)
- ✅ Все назначения водителей (driver_assignments)
- ✅ Все логи аудита (operator_audit_log)

## Что сохраняется

- ✅ Все водители (drivers)
- ✅ Все операторы (operators)

## Способы запуска

### Способ 1: Использование bash скрипта (рекомендуется)

```bash
./cleanup-db.sh
```

### Способ 2: Прямое выполнение SQL

```bash
docker exec -i taxi-postgres psql -U taxi_operator -d taxi_service < infrastructure/postgres/cleanup_all_except_drivers_operators.sql
```

### Способ 3: Через psql напрямую

```bash
docker exec -it taxi-postgres psql -U taxi_operator -d taxi_service
```

Затем выполните содержимое файла `infrastructure/postgres/cleanup_all_except_drivers_operators.sql`

## Проверка результата

После выполнения скрипта вы увидите статистику:
- Заказы: 0
- Клиенты: 0
- Водители: 15 (или сколько было)
- Операторы: 1 (admin)

## Примечания

⚠️ **ВНИМАНИЕ**: Эта операция необратима! Все данные будут удалены без возможности восстановления.

✅ Скрипт безопасен - он не удаляет структуру таблиц, только данные.


