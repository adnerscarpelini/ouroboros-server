using Ouroboros.Backoffice;

await using var app = BackofficeHost.Build(args);
app.UsePipeline();
app.Run();
return 0;
