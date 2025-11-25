-- Скрипт для создания тестовых водителей с рандомными данными

SET search_path TO taxi_service, public;

-- Список популярных марок машин
-- Список имен для водителей
-- Генерация российских номеров

DO $$
DECLARE
    car_makes TEXT[] := ARRAY['Lada', 'Toyota', 'Hyundai', 'Kia', 'Volkswagen', 'Nissan', 'Renault', 'Skoda', 'Ford', 'Chevrolet', 'Mazda', 'Mitsubishi', 'Honda', 'BMW', 'Mercedes-Benz', 'Audi', 'Lexus', 'Volvo'];
    car_models TEXT[] := ARRAY['Camry', 'Corolla', 'Solaris', 'Rio', 'Polo', 'Sentra', 'Logan', 'Octavia', 'Focus', 'Cruze', 'CX-5', 'Outlander', 'Civic', '320i', 'C-Class', 'A4', 'ES', 'XC60'];
    car_colors TEXT[] := ARRAY['Белый', 'Черный', 'Серебристый', 'Серый', 'Синий', 'Красный', 'Бежевый'];
    first_names TEXT[] := ARRAY['Иван', 'Александр', 'Дмитрий', 'Сергей', 'Андрей', 'Алексей', 'Максим', 'Владимир', 'Николай', 'Павел'];
    last_names TEXT[] := ARRAY['Иванов', 'Петров', 'Сидоров', 'Смирнов', 'Кузнецов', 'Попов', 'Соколов', 'Лебедев', 'Новиков', 'Морозов'];
    russian_letters TEXT := 'АВЕКМНОРСТУХ';
    region_codes TEXT[] := ARRAY['136', '36', '31', '77', '777'];
    i INTEGER;
    driver_id UUID;
    full_name TEXT;
    phone TEXT;
    license_num TEXT;
    car_make TEXT;
    car_model TEXT;
    car_color TEXT;
    plate_num TEXT;
    rating NUMERIC(3,2);
    status_val TEXT;
    region_code TEXT;
    letter1 CHAR;
    letter2 CHAR;
    letter3 CHAR;
BEGIN
    -- Создаем 15 случайных водителей
    FOR i IN 1..15 LOOP
        -- Генерируем имя
        full_name := first_names[1 + floor(random() * array_length(first_names, 1))::INT] || ' ' || 
                     last_names[1 + floor(random() * array_length(last_names, 1))::INT];
        
        -- Генерируем телефон
        phone := '+7999' || lpad(floor(random() * 10000000)::TEXT, 7, '0');
        
        -- Генерируем номер лицензии
        license_num := 'LIC-' || lpad(i::TEXT, 4, '0');
        
        -- Генерируем марку и модель машины
        car_make := car_makes[1 + floor(random() * array_length(car_makes, 1))::INT];
        car_model := car_models[1 + floor(random() * array_length(car_models, 1))::INT];
        car_color := car_colors[1 + floor(random() * array_length(car_colors, 1))::INT];
        
        -- Генерируем российский номер (формат: А123БВ 136)
        letter1 := substr(russian_letters, 1 + floor(random() * length(russian_letters))::INT, 1);
        letter2 := substr(russian_letters, 1 + floor(random() * length(russian_letters))::INT, 1);
        letter3 := substr(russian_letters, 1 + floor(random() * length(russian_letters))::INT, 1);
        region_code := region_codes[1 + floor(random() * array_length(region_codes, 1))::INT];
        plate_num := letter1 || 
                     floor(random() * 10)::TEXT || 
                     floor(random() * 10)::TEXT || 
                     floor(random() * 10)::TEXT || 
                     letter2 || 
                     letter3 || 
                     ' ' || 
                     region_code;
        
        -- Генерируем рейтинг от 3.5 до 5.0
        rating := 3.5 + (random() * 1.5);
        
        -- Случайный статус (большинство available)
        IF random() < 0.8 THEN
            status_val := 'available';
        ELSIF random() < 0.9 THEN
            status_val := 'offline';
        ELSE
            status_val := 'on_ride';
        END IF;
        
        -- Вставляем водителя
        INSERT INTO drivers (
            driver_id,
            full_name,
            phone,
            license_number,
            car_make,
            car_model,
            car_color,
            plate_number,
            status,
            is_verified,
            current_rating,
            completed_rides
        ) VALUES (
            gen_random_uuid(),
            full_name,
            phone,
            license_num,
            car_make,
            car_model,
            car_color,
            plate_num,
            status_val::driver_status,
            TRUE,
            rating,
            floor(random() * 100)::INTEGER
        )
        ON CONFLICT (license_number) DO NOTHING;
    END LOOP;
    
    RAISE NOTICE 'Создано 15 тестовых водителей';
END $$;

-- Показываем созданных водителей
SELECT 
    full_name,
    phone,
    car_make || ' ' || car_model as car,
    plate_number,
    status,
    current_rating,
    is_verified
FROM drivers
ORDER BY current_rating DESC;


