FROM php:8.4-cli

RUN docker-php-ext-install pdo_mysql

RUN printf "display_errors=Off\nlog_errors=On\nerror_reporting=E_ALL\n" \
    > /usr/local/etc/php/conf.d/security.ini

WORKDIR /app

COPY public/ /app/public/
COPY src/ /app/src/
COPY database/ /app/database/
COPY config/ /app/config/
COPY scripts/reset_demo_player.php /app/scripts/reset_demo_player.php
COPY scripts/init_demo_player.php /app/scripts/init_demo_player.php
COPY scripts/player_session.php /app/scripts/player_session.php
COPY scripts/set_worker_upgrade_prices.php /app/scripts/set_worker_upgrade_prices.php
COPY scripts/set_building_prices.php /app/scripts/set_building_prices.php

EXPOSE 8080

CMD ["sh", "-c", "php /app/database/migrate.php && php /app/scripts/init_demo_player.php && exec php -S 0.0.0.0:8080 -t public public/index.php"]