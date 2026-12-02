FROM php:8.4-cli

RUN docker-php-ext-install pdo_mysql

WORKDIR /app

COPY public/ /app/public/
COPY src/ /app/src/
COPY database/ /app/database/

EXPOSE 8080

CMD ["php", "-S", "0.0.0.0:8080", "-t", "public", "public/index.php"]
