# GoldBull.Workflow.Steps.RabbitMq

Publishes to RabbitMQ with publisher confirms as the workflow step `RabbitMq/Publish`, and turns the messages of a queue
into workflow starts and events. Connections of type `rabbitmq` hold the address and the credentials of a broker.
