package main

import (
	"context"
	"fmt"
	"sync"
	"time"
)

type Job struct {
	ID   int
	Work func(ctx context.Context) error
}

func pool(ctx context.Context, size int, jobs <-chan Job) <-chan error {
	errs := make(chan error)
	var wg sync.WaitGroup
	for i := 0; i < size; i++ {
		wg.Add(1)
		go func() {
			defer wg.Done()
			for job := range jobs {
				if err := job.Work(ctx); err != nil {
					errs <- fmt.Errorf("job %d: %w", job.ID, err)
				}
			}
		}()
	}
	go func() { wg.Wait(); close(errs) }()
	return errs
}

func main() {
	ctx, cancel := context.WithTimeout(context.Background(), 5*time.Second)
	defer cancel()
	jobs := make(chan Job)
	go func() {
		defer close(jobs)
		for i := 1; i <= 100; i++ {
			jobs <- Job{ID: i, Work: func(ctx context.Context) error { return ctx.Err() }}
		}
	}()
	for err := range pool(ctx, 8, jobs) {
		fmt.Println(err)
	}
}
