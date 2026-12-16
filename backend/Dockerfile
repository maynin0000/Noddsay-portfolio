FROM eclipse-temurin:21-jdk AS build
WORKDIR /workspace
COPY .mvn .mvn
COPY mvnw pom.xml ./
RUN chmod +x mvnw
COPY src src
RUN ./mvnw -B -ntp package

FROM eclipse-temurin:21-jre
WORKDIR /app
RUN groupadd --system noddsay && useradd --system --gid noddsay --home-dir /app noddsay
RUN mkdir -p /var/lib/noddsay/camera-logs && chown noddsay:noddsay /var/lib/noddsay/camera-logs && chmod 700 /var/lib/noddsay/camera-logs
COPY --from=build --chown=noddsay:noddsay /workspace/target/backend-0.0.1-SNAPSHOT.jar app.jar
USER noddsay
EXPOSE 8080
ENV SERVER_ADDRESS=0.0.0.0
ENTRYPOINT ["java", "-jar", "/app/app.jar"]
